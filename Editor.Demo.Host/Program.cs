using System;
using Microsoft.AspNetCore.Builder;

namespace Editor.Demo.Host
{
    internal static class Program
    {
        // dotnet run --project Editor.Demo.Host [-- --port 5080]
        public static int Main(string[] args)
        {
            var port = 5080;
            for (var i = 0; i < args.Length - 1; i++)
            {
                if (args[i] == "--port" && !int.TryParse(args[i + 1], out port))
                {
                    Console.Error.WriteLine("--port takes a number.");
                    return 2;
                }
            }
            var app = DemoHost.Create("http://127.0.0.1:" + port, quiet: false);
            Console.WriteLine("Editor demo: http://127.0.0.1:" + port + "/editor-demo.html  and  /editor-playground.html");
            app.Run();
            return 0;
        }
    }
}
