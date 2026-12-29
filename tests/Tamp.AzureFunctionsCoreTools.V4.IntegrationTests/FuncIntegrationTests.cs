using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using Tamp;
using Xunit;
using Xunit.Abstractions;

namespace Tamp.AzureFunctionsCoreTools.V4.IntegrationTests;

/// <summary>
/// Exercises the wrapper against a real <c>func</c> binary. Avoids
/// verbs that require an authenticated Azure subscription — those
/// are consumer-pipeline territory. Sticks to <c>--version</c> and
/// <c>--help</c> shape probes.
/// </summary>
public sealed class FuncIntegrationTests
{
    private readonly ITestOutputHelper _output;

    public FuncIntegrationTests(ITestOutputHelper output) => _output = output;

    private static string? ResolveOnPath(string baseName)
    {
        var pathEnv = Environment.GetEnvironmentVariable("PATH") ?? "";
        var names = OperatingSystem.IsWindows()
            ? new[] { $"{baseName}.cmd", $"{baseName}.exe", $"{baseName}.bat", $"{baseName}.ps1", baseName }
            : new[] { baseName };
        foreach (var dir in pathEnv.Split(Path.PathSeparator))
        {
            if (string.IsNullOrEmpty(dir)) continue;
            foreach (var n in names)
            {
                var c = Path.Combine(dir, n);
                if (File.Exists(c)) return c;
            }
        }
        return null;
    }

    private static Tool ResolveTool() =>
        new(AbsolutePath.Create(ResolveOnPath("func")
            ?? throw new InvalidOperationException("func not found on PATH. Install: npm i -g azure-functions-core-tools@4")));

    private CaptureResult Run(CommandPlan plan)
    {
        _output.WriteLine($"$ {plan.Executable} {string.Join(' ', plan.Arguments)}");
        var result = ProcessRunner.Capture(plan);
        foreach (var line in result.Lines)
            _output.WriteLine($"  [{line.Type}] {line.Text}");
        _output.WriteLine($"  → exit {result.ExitCode}");
        return result;
    }

    [Fact]
    public void Version_Reports_4_x()
    {
        var tool = ResolveTool();
        var plan = Func.Version(tool);
        var result = Run(plan);
        Assert.Equal(0, result.ExitCode);
        Assert.Matches(@"^4\.\d+\.\d+", result.StdoutText.Trim());
    }

    [Fact]
    public void Raw_Help_Lists_Available_Contexts()
    {
        var tool = ResolveTool();
        var plan = Func.Raw(tool, "--help");
        var result = Run(plan);
        Assert.Equal(0, result.ExitCode);
        var combined = result.StdoutText + result.StderrText;
        foreach (var context in new[] { "azure", "bundles", "durable", "extensions", "kubernetes", "settings", "templates" })
        {
            Assert.Contains(context, combined);
        }
    }

    [Fact]
    public void Raw_Publish_Help_Surfaces_Expected_Flags()
    {
        var tool = ResolveTool();
        var plan = Func.Raw(tool, "azure", "functionapp", "publish", "--help");
        var result = Run(plan);
        Assert.Equal(0, result.ExitCode);
        var combined = result.StdoutText + result.StderrText;
        foreach (var flag in new[] { "--build", "--no-build", "--slot", "--access-token", "--access-token-stdin", "--show-keys", "--publish-local-settings", "--force" })
        {
            Assert.Contains(flag, combined);
        }
    }

    /// <summary>
    /// #19: publishes to a stand-in for Azure on this machine, with a made-up token, so nothing leaves it. func
    /// gets as far as <c>dotnet build</c>, where a stub project reports what it was given and fails the build.
    /// </summary>
    [Theory]
    [InlineData("--configuration Release -p:Foo=bar", "BUILD REACHED Configuration=[Release] Foo=[bar]")]
    [InlineData("-p:Foo=bar", "BUILD REACHED Configuration=[] Foo=[bar]")] // replaces func's own --configuration release
    public void Publish_Hands_DotnetCliParams_To_Dotnet_Build(string dotnetCliParams, string expected)
    {
        using var azure = new StandInAzure();
        var app = Path.Combine(AppContext.BaseDirectory, "stub-app", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(app);
        File.WriteAllText(Path.Combine(app, "host.json"), """{"version":"2.0"}""");
        File.WriteAllText(Path.Combine(app, "local.settings.json"),
            """{"IsEncrypted":false,"Values":{"FUNCTIONS_WORKER_RUNTIME":"dotnet"}}""");
        File.WriteAllText(Path.Combine(app, "app.csproj"), """
            <Project DefaultTargets="Build">
              <PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup>
              <Target Name="Restore" />
              <Target Name="Build"><Error Text="BUILD REACHED Configuration=[$(Configuration)] Foo=[$(Foo)]" /></Target>
            </Project>
            """);

        var clock = System.Diagnostics.Stopwatch.StartNew();
        var result = Run(Func.Publish(ResolveTool(), s => s
            .SetAppName(StandInAzure.AppName)
            .SetSubscription("made-up-subscription")
            .SetDotnetCliParams(dotnetCliParams)
            .SetManagementUrl(azure.Url)
            .SetAccessToken(new Secret("made-up token", "made-up-token"))
            .SetWorkingDirectory(app)
            .SetEnv("FUNCTIONS_CORE_TOOLS_TELEMETRY_OPTOUT", "1")));
        _output.WriteLine($"  elapsed {clock.Elapsed}");

        Assert.Contains(expected, result.StdoutText + result.StderrText);
        Assert.NotEqual(0, result.ExitCode);
    }

    /// <summary>Answers the management calls <c>func azure functionapp publish</c> makes before it builds.</summary>
    private sealed class StandInAzure : IDisposable
    {
        public const string AppName = "tamp-made-up-app";
        private const string SiteId = "/subscriptions/s/resourceGroups/g/providers/Microsoft.Web/sites/" + AppName;
        private readonly HttpListener _listener = new();

        public StandInAzure()
        {
            using (var probe = new TcpListener(IPAddress.Loopback, 0))
            {
                probe.Start();
                Url = $"http://localhost:{((IPEndPoint)probe.LocalEndpoint).Port}";
            }
            _listener.Prefixes.Add(Url + "/");
            _listener.Start();
            _ = Task.Run(ServeAsync);
        }

        public string Url { get; }

        public void Dispose() => _listener.Close();

        private async Task ServeAsync()
        {
            try
            {
                while (true)
                {
                    var context = await _listener.GetContextAsync();
                    var body = Encoding.UTF8.GetBytes(Answer(context.Request.Url!.AbsolutePath));
                    context.Response.ContentType = "application/json";
                    await context.Response.OutputStream.WriteAsync(body);
                    context.Response.Close();
                }
            }
            catch (Exception e) when (e is HttpListenerException or ObjectDisposedException)
            {
                // The test is over.
            }
        }

        private static string Answer(string path)
        {
            if (path.Contains("ResourceGraph", StringComparison.OrdinalIgnoreCase))
                return $$$"""{"count":1,"data":{"rows":[["{{{SiteId}}}"]]}}""";
            if (path.Contains("AppSettings", StringComparison.OrdinalIgnoreCase))
                return """{"properties":{"AzureWebJobsStorage":"x","FUNCTIONS_EXTENSION_VERSION":"~4","FUNCTIONS_WORKER_RUNTIME":"dotnet"}}""";
            return $$$"""{"id":"{{{SiteId}}}","kind":"functionapp","properties":{"hostNames":[],"sku":"Dynamic"}}""";
        }
    }
}
