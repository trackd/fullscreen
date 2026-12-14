using Microsoft.AspNetCore.Components.WebAssembly.Hosting;

var builder = WebAssemblyHostBuilder.CreateDefault(args);
builder.RootComponents.Add<Fullscreen.Designer.Web.App>("#app");
await builder.Build().RunAsync();
