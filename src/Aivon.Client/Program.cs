using Aivon.Client;
using Aivon.Client.Services;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;
using Microsoft.AspNetCore.Components.WebAssembly.Http;
using Radzen;

var builder = WebAssemblyHostBuilder.CreateDefault(args);
builder.RootComponents.Add<App>("#app");
builder.RootComponents.Add<HeadOutlet>("head::after");

builder.Services.AddAuthorizationCore();
builder.Services.AddScoped<BffAuthenticationStateProvider>();
builder.Services.AddScoped<AuthenticationStateProvider>(
    services => services.GetRequiredService<BffAuthenticationStateProvider>());
builder.Services.AddScoped<AntiforgeryTokenService>();
builder.Services.AddScoped<AuthApiClient>();
builder.Services.AddScoped<CustomerApiClient>();
builder.Services.AddScoped<AivonApiClient>();
builder.Services.AddScoped<DialogService>();
builder.Services.AddScoped<NotificationService>();
builder.Services.AddScoped<TooltipService>();
builder.Services.AddScoped<ContextMenuService>();

builder.Services.AddScoped(_ =>
{
    var handler = new WebAssemblyHttpMessageHandler
    {
        DefaultBrowserRequestCredentials = BrowserRequestCredentials.SameOrigin
    };
    return new HttpClient(handler)
    {
        BaseAddress = new Uri(builder.HostEnvironment.BaseAddress)
    };
});

await builder.Build().RunAsync();
