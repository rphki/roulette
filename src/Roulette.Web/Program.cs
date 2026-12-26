using System.Runtime.InteropServices.JavaScript;
using System.Runtime.Versioning;
using Roulette.Demo;

[assembly: SupportedOSPlatform("browser")]

// demo.js calls DemoHost.Send. There is nothing to run at start.
return;

public static partial class DemoHost
{
    private static readonly DemoApi Api = new(new(TimeProvider.System, () => Random.Shared.Next(0, 37)));

    /// <summary>Returns the HTTP status and the JSON body.</summary>
    [JSExport]
    public static string[] Send(string method, string path, string? authorization, string? body)
    {
        var response = Api.Handle(method, path, authorization, body);
        return [response.Status.ToString(), response.Body];
    }
}
