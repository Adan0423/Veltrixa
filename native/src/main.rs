#![cfg_attr(all(target_os = "windows", not(test)), windows_subsystem = "windows")]

use std::ffi::OsStr;
use std::os::windows::ffi::OsStrExt;
use std::ptr;

type Handle = *mut std::ffi::c_void;
type Bool = i32;

#[repr(C)]
struct Luid {
    low_part: u32,
    high_part: i32,
}

#[repr(C)]
struct LuidAndAttributes {
    luid: Luid,
    attributes: u32,
}

#[repr(C)]
struct TokenPrivileges {
    privilege_count: u32,
    privileges: [LuidAndAttributes; 1],
}

const TOKEN_ADJUST_PRIVILEGES: u32 = 0x0020;
const TOKEN_QUERY: u32 = 0x0008;
const SE_PRIVILEGE_ENABLED: u32 = 0x00000002;
const SYSTEM_MEMORY_LIST_INFORMATION: i32 = 80;
const MEMORY_PURGE_STANDBY_LIST: i32 = 4;

#[link(name = "kernel32")]
extern "system" {
    fn GetCurrentProcess() -> Handle;
    fn GetLastError() -> u32;
    fn CloseHandle(handle: Handle) -> Bool;
}

#[link(name = "advapi32")]
extern "system" {
    fn OpenProcessToken(process: Handle, desired_access: u32, token: *mut Handle) -> Bool;
    fn LookupPrivilegeValueW(system_name: *const u16, name: *const u16, luid: *mut Luid) -> Bool;
    fn AdjustTokenPrivileges(
        token: Handle,
        disable_all: Bool,
        new_state: *const TokenPrivileges,
        buffer_length: u32,
        previous_state: *mut TokenPrivileges,
        return_length: *mut u32,
    ) -> Bool;
}

#[link(name = "ntdll")]
extern "system" {
    fn NtSetSystemInformation(
        information_class: i32,
        system_information: *mut std::ffi::c_void,
        information_length: u32,
    ) -> i32;
}

fn utf16(value: &str) -> Vec<u16> {
    OsStr::new(value).encode_wide().chain(std::iter::once(0)).collect()
}

fn purge_standby() -> Result<(), String> {
    unsafe {
        let mut token: Handle = ptr::null_mut();
        if OpenProcessToken(GetCurrentProcess(), TOKEN_ADJUST_PRIVILEGES | TOKEN_QUERY, &mut token) == 0 {
            return Err(format!("No se pudo abrir el token del proceso. Win32 {}", GetLastError()));
        }

        let privilege_name = utf16("SeProfileSingleProcessPrivilege");
        let mut luid = Luid { low_part: 0, high_part: 0 };
        if LookupPrivilegeValueW(ptr::null(), privilege_name.as_ptr(), &mut luid) == 0 {
            CloseHandle(token);
            return Err(format!("No se encontro el privilegio requerido. Win32 {}", GetLastError()));
        }

        let state = TokenPrivileges {
            privilege_count: 1,
            privileges: [LuidAndAttributes {
                luid,
                attributes: SE_PRIVILEGE_ENABLED,
            }],
        };
        if AdjustTokenPrivileges(token, 0, &state, 0, ptr::null_mut(), ptr::null_mut()) == 0 {
            let error = GetLastError();
            CloseHandle(token);
            return Err(format!("No se pudo habilitar el privilegio. Win32 {error}"));
        }

        let mut command = MEMORY_PURGE_STANDBY_LIST;
        let status = NtSetSystemInformation(
            SYSTEM_MEMORY_LIST_INFORMATION,
            (&mut command as *mut i32).cast(),
            std::mem::size_of::<i32>() as u32,
        );

        CloseHandle(token);
        if status != 0 {
            return Err(format!("NTSTATUS 0x{status:08X}"));
        }
        Ok(())
    }
}

fn main() {
    let purge_requested = std::env::args().nth(1).as_deref() == Some("purge");
    if !purge_requested {
        std::process::exit(2);
    }

    match purge_standby() {
        Ok(_) => {}
        Err(_) => std::process::exit(1),
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn encodes_privilege_name_as_utf16() {
        let value = utf16("SeProfileSingleProcessPrivilege");
        assert_eq!(value.last(), Some(&0));
        assert!(value.len() > 1);
    }
}
