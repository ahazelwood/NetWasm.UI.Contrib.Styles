using System.Runtime.InteropServices.JavaScript;
using Examples;
using NetWasm.UI.Browser;

namespace StylesTargetsSample;

public static partial class Program
{
    [JSExport("start")]
    public static void Start()
    {
        // The router reads the base path from <base href>, so the site also works under a sub-path.
        BrowserApp.Start(new Shell(Site.Content), "#app");
    }
}
