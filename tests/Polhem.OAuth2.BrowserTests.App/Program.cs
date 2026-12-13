using Microsoft.AspNetCore.Components.WebAssembly.Hosting;
using Polhem.OAuth2.BrowserTests.App;

var builder = WebAssemblyHostBuilder.CreateDefault(args);
builder.RootComponents.Add<SignInPage>("#app");
await builder.Build().RunAsync();
