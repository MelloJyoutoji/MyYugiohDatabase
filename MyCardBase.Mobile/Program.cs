using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;
using MyCardBase.Mobile;

var builder = WebAssemblyHostBuilder.CreateDefault(args);
builder.RootComponents.Add<App>("#app");
builder.RootComponents.Add<HeadOutlet>("head::after");

var apiBaseUrl = builder.Configuration["ApiBaseUrl"];
var baseUri = Uri.TryCreate(apiBaseUrl, UriKind.Absolute, out var configuredUri)
    ? configuredUri
    : new Uri(builder.HostEnvironment.BaseAddress);
builder.Services.AddScoped(sp => new HttpClient
{
    BaseAddress = new Uri(baseUri.AbsoluteUri.TrimEnd('/') + "/"),
    Timeout = TimeSpan.FromSeconds(15)
});
builder.Services.AddScoped<ApiKeyStore>();
builder.Services.AddScoped<MobileApiClient>();

await builder.Build().RunAsync();
