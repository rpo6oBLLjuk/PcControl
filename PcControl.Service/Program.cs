using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using PcControl.Core;
using PcControl.Service;

var builder = WebApplication.CreateBuilder(args);
builder.Host.UseWindowsService(options => options.ServiceName = "PcControl Service");
builder.Services.Configure<ServiceOptions>(builder.Configuration.GetSection(ServiceOptions.SectionName));
builder.Services.Configure<DockerContainerOptions>(builder.Configuration.GetSection("PcControl:Docker"));
builder.Services.AddSingleton<IComputerStatusProvider, ComputerStatusProvider>();
builder.Services.AddSingleton<IAudioController, CoreAudioController>();
builder.Services.AddSingleton<IShutdownController, ShutdownController>();
builder.Services.AddSingleton(new ShutdownScheduleState(Path.Combine(
    Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "PcControl", "shutdown-state.json")));
builder.Services.AddSingleton<MediaController>();
builder.Services.AddSingleton<IMediaController>(services => services.GetRequiredService<MediaController>());
builder.Services.AddSingleton<IMonitorController, PcControl.Service.MonitorController>();
builder.Services.AddHostedService<Worker>();
builder.Services.AddHostedService<DockerContainerWorker>();
builder.Services.AddHostedService<PipeServer>();

var options = builder.Configuration
    .GetSection(ServiceOptions.SectionName)
    .Get<ServiceOptions>() ?? new ServiceOptions();

builder.WebHost.UseUrls(options.ApiUrl);
var app = builder.Build();
app.MapServiceApi(options);
app.MapAliceSkill(options);
await app.RunAsync();
