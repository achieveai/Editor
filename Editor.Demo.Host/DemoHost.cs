using System;
using System.IO;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Editor.Demo.Host
{
    /// <summary>The static host of the editor's dev pages. Loopback only, never cached.</summary>
    public static class DemoHost
    {
        /// <summary>The folder of Editor.sln: found from the host's own folder, so a run from bin/ and a test both work.</summary>
        public static string FindRepoRoot()
        {
            for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
            {
                if (File.Exists(Path.Combine(dir.FullName, "Editor.sln"))) return dir.FullName;
            }
            throw new InvalidOperationException("Editor.sln was not found above " + AppContext.BaseDirectory + ".");
        }

        /// <summary>
        /// Builds the host, not started. <paramref name="url"/> is a loopback address; port 0 picks a free port
        /// (read it from <c>app.Urls</c> after <c>StartAsync</c>).
        /// </summary>
        public static WebApplication Create(string url, bool quiet)
        {
            var root = FindRepoRoot();
            var demo = Path.Combine(root, "Editor.Demo", "wwwroot");
            var bundle = Path.Combine(demo, "js", "Editor.Demo.js");
            if (!File.Exists(bundle))
            {
                throw new FileNotFoundException(
                    "The pages' script is not built. Run: dotnet build Editor.Demo\\Editor.Demo.csproj", bundle);
            }

            var builder = WebApplication.CreateBuilder();
            builder.WebHost.UseUrls(url);
            if (quiet) builder.Logging.ClearProviders();
            var app = builder.Build();

            var files = new CompositeFileProvider(
                new PhysicalFileProvider(demo),
                new PhysicalFileProvider(Path.Combine(root, "Editor.Control", "wwwroot")),
                new PhysicalFileProvider(Path.Combine(root, "Editor.Demo.Host", "wwwroot")));
            var types = new FileExtensionContentTypeProvider();
            types.Mappings[".mjs"] = "text/javascript";
            types.Mappings[".map"] = "application/json";

            app.UseStaticFiles(new StaticFileOptions
            {
                FileProvider = files,
                ContentTypeProvider = types,
                // A dev host: a rebuilt bundle must show on the next load.
                OnPrepareResponse = ctx => ctx.Context.Response.Headers["Cache-Control"] = "no-store",
            });
            app.MapGet("/", ctx =>
            {
                ctx.Response.Redirect("/editor-playground.html");
                return System.Threading.Tasks.Task.CompletedTask;
            });
            return app;
        }
    }
}
