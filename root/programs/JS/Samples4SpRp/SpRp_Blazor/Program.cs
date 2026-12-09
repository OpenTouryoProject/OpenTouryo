using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;
using SpRp_Blazor;

var builder = WebAssemblyHostBuilder.CreateDefault(args);
builder.RootComponents.Add<App>("#app");
builder.RootComponents.Add<HeadOutlet>("head::after");

builder.Services.AddScoped(sp => new HttpClient { BaseAddress = new Uri(builder.HostEnvironment.BaseAddress) });

// IdP endpoints: the stub by default, Keycloak with wwwroot/appsettings.KCK.json (#752)
Constants.Configure(builder.Configuration);

// Sign in with the SPA PKCE profile (#649)
builder.Services.AddScoped<SpRp_Blazor.Touryo.OAuthOidc>();

await builder.Build().RunAsync();
