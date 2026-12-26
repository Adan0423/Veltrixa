use std::{
    mem::zeroed,
    ptr::{null, null_mut},
};
use windows_sys::{
    core::w,
    Win32::{
        Foundation::*,
        Graphics::Gdi::*,
        System::LibraryLoader::GetModuleHandleW,
        UI::{HiDpi::*, Input::KeyboardAndMouse::*, WindowsAndMessaging::*},
    },
};

use std::cell::Cell;

#[repr(C)]
#[derive(Clone, Copy, Default)]
pub struct Sample {
    used: f64,
    standby: i64,
    percent: f64,
    status: i32,
}

type Read = extern "system" fn(i32, *mut Sample);
struct Island {
    sample: Cell<Sample>,
    read: Read,
    dark: bool,
    interval: u32,
    result: Cell<i32>,
    icon: HICON,
}

fn px(n: i32, dpi: u32) -> i32 {
    (n * dpi as i32 + 48) / 96
}

unsafe fn fill(dc: HDC, r: RECT, color: u32) {
    let brush = CreateSolidBrush(color);
    FillRect(dc, &r, brush);
    DeleteObject(brush);
}

unsafe fn paint(hwnd: HWND, data: &Island) {
    let mut ps = zeroed();
    let target = BeginPaint(hwnd, &mut ps);
    let mut area = zeroed();
    GetClientRect(hwnd, &mut area);
    let dpi = GetDpiForWindow(hwnd);
    let p = |v| px(v, dpi);
    let dc = CreateCompatibleDC(target);
    let bitmap = CreateCompatibleBitmap(target, area.right, area.bottom);
    let old = SelectObject(dc, bitmap);
    let (bg, fg, label, blue, teal, track) = if data.dark {
        (0x24211f, 0xfafafa, 0xcfc9c4, 0xffb783, 0xc8d765, 0x453c34)
    } else {
        (0xfafafa, 0x241b17, 0x64564b, 0xd45a14, 0x787e08, 0xfeeae3)
    };
    fill(dc, area, bg);
    SetBkMode(dc, TRANSPARENT as i32);
    let sample = data.sample.get();
    let text = |x, y, size, weight, color, s: &str| {
        let font = CreateFontW(
            -p(size),
            0,
            0,
            0,
            weight,
            0,
            0,
            0,
            1,
            0,
            0,
            5,
            0,
            w!("Segoe UI"),
        );
        let prev = SelectObject(dc, font);
        SetTextColor(dc, color);
        let wide: Vec<_> = s.encode_utf16().collect();
        TextOutW(dc, p(x), p(y), wide.as_ptr(), wide.len() as i32);
        SelectObject(dc, prev);
        DeleteObject(font);
    };
    if !data.icon.is_null() {
        DrawIconEx(
            dc,
            p(8),
            p(14),
            data.icon,
            p(24),
            p(24),
            0,
            null_mut(),
            DI_NORMAL,
        );
    }
    text(40, 5, 11, 400, label, "RAM en uso");
    text(
        120,
        5,
        11,
        400,
        label,
        match sample.status {
            1 => "Limpiando",
            2 => "Caché ✓",
            3 => "Error",
            _ => "En caché",
        },
    );
    let used = if sample.used < 0.0 {
        "—".into()
    } else {
        format!("{:.1} GB", sample.used)
    };
    let cache = match sample.standby {
        n if n < 0 => "—".to_owned(),
        n if n < 1073741824 => format!("{:.0} MB", n as f64 / 1048576.0),
        n => format!("{:.1} GB", n as f64 / 1073741824.0),
    };
    text(40, 21, 14, 600, fg, &used);
    text(120, 21, 14, 600, teal, &cache);
    text(195, 13, 14, 400, label, "⌄");
    fill(
        dc,
        RECT {
            left: p(215),
            top: p(9),
            right: p(245),
            bottom: p(39),
        },
        track,
    );
    text(
        223,
        13,
        17,
        600,
        blue,
        if sample.status == 1 { "…" } else { "↯" },
    );
    let bar = RECT {
        left: p(9),
        right: p(243),
        top: p(47),
        bottom: p(50),
    };
    fill(dc, bar, track);
    fill(
        dc,
        RECT {
            right: p(9 + (234.0 * sample.percent.clamp(0., 100.) / 100.).round() as i32),
            ..bar
        },
        blue,
    );
    BitBlt(target, 0, 0, area.right, area.bottom, dc, 0, 0, SRCCOPY);
    SelectObject(dc, old);
    DeleteObject(bitmap);
    DeleteDC(dc);
    EndPaint(hwnd, &ps);
}

unsafe fn refresh(hwnd: HWND, d: &Island, clean: bool) {
    let mut sample = d.sample.get();
    (d.read)(clean as i32, &mut sample);
    d.sample.set(sample);
    SetTimer(
        hwnd,
        1,
        if sample.status == 1 { 150 } else { d.interval },
        None,
    );
    InvalidateRect(hwnd, null(), 0);
}

unsafe extern "system" fn procedure(hwnd: HWND, msg: u32, wp: WPARAM, lp: LPARAM) -> LRESULT {
    let ptr = GetWindowLongPtrW(hwnd, GWLP_USERDATA) as *const Island;
    if ptr.is_null() {
        return DefWindowProcW(hwnd, msg, wp, lp);
    }
    // The owner keeps this object alive until DestroyWindow returns on this thread.
    let d = &*ptr;
    match msg {
        WM_PAINT => paint(hwnd, d),
        WM_TIMER => {
            if IsIconic(hwnd) == 0 {
                refresh(hwnd, d, false)
            }
        }
        WM_CLOSE => d.result.set(0),
        WM_LBUTTONDOWN => {
            let x = lp as i16 as i32;
            let dpi = GetDpiForWindow(hwnd);
            if x < px(36, dpi) {
                ReleaseCapture();
                SendMessageW(hwnd, WM_NCLBUTTONDOWN, HTCAPTION as usize, 0);
            } else if x >= px(211, dpi) {
                if d.sample.get().status != 1 {
                    refresh(hwnd, d, true)
                }
            } else {
                d.result.set(1)
            }
        }
        WM_KEYDOWN if wp == VK_RETURN as usize || wp == VK_SPACE as usize => d.result.set(1),
        WM_CONTEXTMENU => {
            let menu = CreatePopupMenu();
            for (id, name) in [
                (2, w!("Resumen")),
                (3, w!("Hardware")),
                (4, w!("Procesos")),
                (5, w!("Liberar caché Standby")),
                (6, w!("Minimizar")),
                (7, w!("Cerrar")),
            ] {
                AppendMenuW(menu, MF_STRING, id, name);
            }
            let mut pos = zeroed();
            GetCursorPos(&mut pos);
            let cmd = TrackPopupMenu(
                menu,
                TPM_RETURNCMD | TPM_RIGHTBUTTON,
                pos.x,
                pos.y,
                0,
                hwnd,
                null(),
            );
            DestroyMenu(menu);
            match cmd {
                2..=4 => d.result.set(cmd),
                5 => refresh(hwnd, d, true),
                6 => {
                    ShowWindow(hwnd, SW_MINIMIZE);
                }
                7 => d.result.set(0),
                _ => {}
            }
        }
        WM_DPICHANGED => {
            let r = &*(lp as *const RECT);
            SetWindowPos(
                hwnd,
                HWND_TOPMOST,
                r.left,
                r.top,
                px(252, wp as u16 as u32),
                px(58, wp as u16 as u32),
                SWP_NOACTIVATE,
            );
        }
        _ => return DefWindowProcW(hwnd, msg, wp, lp),
    }
    0
}

/// The caller owns the callback and position for the entire synchronous window loop.
#[no_mangle]
pub unsafe extern "system" fn run_island(
    read: Read,
    pos: *mut POINT,
    dark: i32,
    interval: u32,
) -> i32 {
    let instance = GetModuleHandleW(null());
    let name = w!("VeltrixaCompact");
    let icon = LoadIconW(instance, 32512usize as _);
    let class = WNDCLASSW {
        hInstance: instance,
        lpfnWndProc: Some(procedure),
        lpszClassName: name,
        hCursor: LoadCursorW(null_mut(), IDC_ARROW),
        hIcon: icon,
        ..zeroed()
    };
    if RegisterClassW(&class) == 0 {
        return -1;
    }
    let mut work = zeroed::<RECT>();
    SystemParametersInfoW(SPI_GETWORKAREA, 0, &mut work as *mut _ as _, 0);
    let dpi = GetDpiForSystem();
    let w = px(252, dpi);
    let h = px(58, dpi);
    if ((*pos).x == -1 && (*pos).y == -1) || MonitorFromPoint(*pos, MONITOR_DEFAULTTONULL).is_null()
    {
        (*pos).x = work.right - w - 24;
        (*pos).y = work.top + 24;
    }
    let hwnd = CreateWindowExW(
        WS_EX_TOPMOST,
        name,
        w!("Veltrixa"),
        WS_POPUP | WS_SYSMENU | WS_MINIMIZEBOX,
        (*pos).x,
        (*pos).y,
        w,
        h,
        null_mut(),
        null_mut(),
        instance,
        null(),
    );
    if hwnd.is_null() {
        UnregisterClassW(name, instance);
        return -1;
    }
    let d = Island {
        sample: Cell::new(Sample::default()),
        read,
        dark: dark != 0,
        interval,
        result: Cell::new(-1),
        icon,
    };
    SetWindowLongPtrW(hwnd, GWLP_USERDATA, &d as *const _ as isize);
    refresh(hwnd, &d, false);
    ShowWindow(hwnd, SW_SHOW);
    let mut msg = zeroed();
    while d.result.get() < 0 && GetMessageW(&mut msg, null_mut(), 0, 0) > 0 {
        TranslateMessage(&msg);
        DispatchMessageW(&msg);
    }
    if IsIconic(hwnd) == 0 {
        let mut r = zeroed();
        GetWindowRect(hwnd, &mut r);
        (*pos).x = r.left;
        (*pos).y = r.top;
    }
    KillTimer(hwnd, 1);
    DestroyWindow(hwnd);
    UnregisterClassW(name, instance);
    d.result.get()
}
