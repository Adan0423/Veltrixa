using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Veltrixa.StandbyService;

Host.CreateDefaultBuilder(args)
    .UseWindowsService(options => options.ServiceName = StandbyPipeWorker.ServiceName)
    .ConfigureServices(services =>
    {
        services.AddHostedService<StandbyPipeWorker>();
        services.AddHostedService<AppLifetimeWorker>();
    })
    .Build()
    .Run();
