// Adapted from the NetWasm.UI site (https://github.com/matengo/NetWasm.UI/tree/main/site, MIT).
using System.Runtime.InteropServices.JavaScript;
using System.Threading.Tasks;

namespace Examples;

/// <summary>The [JSImport] declarations for site.interop.mjs.</summary>
internal static class SiteJs
{
    private const string Module = "site.interop";

    [JSImport("copyText", Module)]
    public static extern void CopyText(string text);

    [JSImport("fetchText", Module)]
    public static extern Task<string> FetchText(string path);

    [JSImport("stylesheetHref", Module)]
    public static extern string StylesheetHref(string fileName);

    [JSImport("setTitle", Module)]
    public static extern void SetTitle(string title);
}
