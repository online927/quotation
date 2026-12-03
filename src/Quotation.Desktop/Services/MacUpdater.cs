using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Quotation.Desktop.Services;

/// <summary>
/// Round 44 (MU-1): the Mac app updates itself from the server like Windows. The zipped .app is downloaded by the app
/// itself (so macOS adds no quarantine flag), unzipped next to the running app, and a small script waits for the app to
/// quit, swaps the .app in place (e.g. /Applications/Quotations.app), signs it for this Mac, clears the quarantine flag and
/// opens it again. If anything fails the old app stays and the person installs the new one by hand (as before).
/// </summary>
public static class MacUpdater
{
    /// <summary>"mac-arm64" (Apple silicon) or "mac-x64" (Intel).</summary>
    public static string Platform => RuntimeInformation.ProcessArchitecture == Architecture.Arm64 ? "mac-arm64" : "mac-x64";

    /// <summary>The running .app bundle ("/Applications/Quotations.app"), or null when not run from one.</summary>
    public static string? CurrentBundle()
    {
        var dir = AppContext.BaseDirectory.TrimEnd('/');
        // …/Quotations.app/Contents/MacOS
        var macOs = new DirectoryInfo(dir);
        var bundle = macOs.Parent?.Parent;
        return bundle is not null && bundle.Name.EndsWith(".app", StringComparison.OrdinalIgnoreCase) ? bundle.FullName : null;
    }

    /// <summary>The shell script that replaces the bundle once the app (process <paramref name="pid"/>) has quit.</summary>
    public static string Script(int pid, string zip, string bundle, string work) => $$"""
        #!/bin/sh
        # Quotations: install the update once the app has closed (made by the app itself).
        while kill -0 {{pid}} 2>/dev/null; do sleep 1; done
        rm -rf "{{work}}" && mkdir -p "{{work}}" || exit 1
        /usr/bin/ditto -x -k "{{zip}}" "{{work}}" || exit 1
        NEW=$(/usr/bin/find "{{work}}" -maxdepth 1 -name "*.app" | /usr/bin/head -n 1)
        [ -n "$NEW" ] || exit 1
        /usr/bin/codesign --force --deep --sign - "$NEW" 2>/dev/null
        /usr/bin/xattr -dr com.apple.quarantine "$NEW" 2>/dev/null
        rm -rf "{{bundle}}.old"
        mv "{{bundle}}" "{{bundle}}.old" || { /usr/bin/open -n "{{bundle}}"; exit 1; }
        # BX-24 (Round 48): if the new app cannot be moved in, the old one is put back, so the app always opens
        if mv "$NEW" "{{bundle}}"; then rm -rf "{{bundle}}.old"; else rm -rf "{{bundle}}"; mv "{{bundle}}.old" "{{bundle}}"; fi
        /usr/bin/open -n "{{bundle}}"
        rm -rf "{{work}}" "{{zip}}"
        """;

    /// <summary>Starts the script; false when the update cannot be installed this way (then: by hand).</summary>
    public static bool Start(string zip)
    {
        try
        {
            if (!MacSupport.IsMac || CurrentBundle() is not { } bundle) return false;
            var work = Path.Combine(Path.GetTempPath(), "tsq-update-" + Guid.NewGuid().ToString("N"));
            var script = Path.Combine(Path.GetTempPath(), "tsq-update-" + Guid.NewGuid().ToString("N") + ".sh");
            File.WriteAllText(script, Script(Environment.ProcessId, zip, bundle, work));
            using var p = Process.Start(new ProcessStartInfo("/bin/sh") { ArgumentList = { script }, UseShellExecute = false });
            return p is not null;
        }
        catch (Exception)
        {
            return false;
        }
    }
}
