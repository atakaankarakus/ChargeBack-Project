using ChargebackService;

var builder = Host.CreateApplicationBuilder(args);
builder.Services.AddWindowsService(options =>
{
    options.ServiceName = "ChargebackDecisionService";
});
builder.Services.AddHostedService<Worker>();

var host = builder.Build();
host.Run();
