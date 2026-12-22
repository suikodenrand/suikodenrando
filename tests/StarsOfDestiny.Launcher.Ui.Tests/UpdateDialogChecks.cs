using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using StarsOfDestiny.Launcher.Core.Updates;

internal static partial class Program
{
    private sealed class FakeLatest(Version next) : HttpMessageHandler
    {
        public int Requests;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            Check(request.RequestUri?.AbsoluteUri == StableRelease.LatestApi, "Preview must never request package bytes.");
            Requests++;
            var names = new[] { $"Stars-of-Destiny-{next}-Setup.exe", StableRelease.Manifest, StableRelease.Signature };
            var data = new
            {
                tag_name = "v" + next,
                draft = false,
                prerelease = false,
                body = "Example release for layout testing\r\n\r\n• Launcher improvements\r\n• Campaign compatibility notes",
                assets = names.Select(name => new
                {
                    name,
                    state = "uploaded",
                    size = name.EndsWith(".exe", StringComparison.Ordinal) ? 96666274 : 128,
                    digest = "sha256:" + new string('a', 64),
                    browser_download_url = StableRelease.ReleasePage + $"/download/v{next}/" + name
                })
            };
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(JsonSerializer.SerializeToUtf8Bytes(data)) });
        }
    }

    private static void CheckUpdateRestart(Type type, string root)
    {
        var installed = new Version(type.Assembly.GetName().Version!.ToString(3));
        string game = Path.Combine(root, "Second copy");
        string prefs = Path.Combine(root, "restart-test");
        string updates = Path.Combine(prefs, "Updates");
        string support = Path.Combine(game, "StarsOfDestiny Setup");
        Directory.CreateDirectory(updates);
        Directory.CreateDirectory(support);
        File.WriteAllText(Path.Combine(game, "Suikoden I and II HD Remaster.exe"), "fixture");
        string pending = Path.Combine(updates, "pending-" + Convert.ToHexString(SHA256.HashData(
            Encoding.UTF8.GetBytes(Path.GetFullPath(game).ToUpperInvariant()))) + ".txt");
        var hashes = new Dictionary<string, string>();
        foreach (string file in new[] { "StarsOfDestiny.Launcher.exe", "StarsOfDestiny Launcher/StarsOfDestiny.DialogueEditor.exe",
            "BepInEx/plugins/ShuffleAnimations.dll",
            "BepInEx/plugins/SuikodenRandomizer/SuikodenRandomizer.dll", "BepInEx/plugins/SuikodenRandomizer/SuikodenRandomizer.Core.dll",
            "BepInEx/plugins/SuikodenRandomizer/SuikodenRandomizer.Shared.dll", "BepInEx/plugins/SuikodenRandomizer/SuikodenRandomizer.Suikoden2.Core.dll" })
        {
            string path = Path.Combine(game, file);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.Copy(type.Assembly.Location, path);
            hashes.Add(file, Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(path))));
        }
        string receipt = Path.Combine(support, "update-install.json");
        File.WriteAllBytes(receipt, JsonSerializer.SerializeToUtf8Bytes(new
        {
            schema = "stars-install-v1",
            package = "Setup",
            version = installed.ToString(),
            hashes
        }));
        CheckRestart(installed, $"Updated to {installed}. Installed files verified.");
        CheckRestart(new Version(installed.Major, installed.Minor, installed.Build + 1),
            $"Setup did not complete. Still running {installed}.");
        string animations = Path.Combine(game, "BepInEx/plugins/ShuffleAnimations.dll");
        File.Delete(animations);
        CheckRestart(installed, "Update incomplete. Check Updates or run Repair before playing.");
        File.Copy(type.Assembly.Location, animations);
        File.AppendAllText(Path.Combine(game, "StarsOfDestiny.Launcher.exe"), "changed");
        CheckRestart(installed, "Update incomplete. Check Updates or run Repair before playing.");

        void CheckRestart(Version expected, string message)
        {
            File.WriteAllText(pending, expected.ToString());
            var opened = new List<ProcessStartInfo>();
            using var form = (Form)Activator.CreateInstance(type, BindingFlags.Instance | BindingFlags.NonPublic, null,
                new object?[] { game, (Action<ProcessStartInfo>)opened.Add, null, false, prefs }, null)!;
            form.ShowInTaskbar = false;
            form.Opacity = 0;
            form.Show();
            var wait = Stopwatch.StartNew();
            while (File.Exists(pending) && wait.Elapsed.TotalSeconds < 10) Application.DoEvents();
            Check(!File.Exists(pending) && opened.Count == 0 && Field<Label>(form, "_status").Text == message,
                "Expected post-update receipt status on the first Shown event: " + message);
            form.Close();
        }
    }

    private static void CheckUpdateDialog(Type type, string game, string prefs)
    {
        var opened = new List<ProcessStartInfo>();
        var directory = Path.Combine(prefs, "update-test");
        using var parent = (Form)Activator.CreateInstance(type, BindingFlags.Instance | BindingFlags.NonPublic, null,
            new object?[] { game, (Action<ProcessStartInfo>)opened.Add, null, false, directory }, null)!;
        var installed = type.Assembly.GetName().Version!;
        var next = new Version(installed.Major, installed.Minor, installed.Build + 1);
        var handler = new FakeLatest(next);
        var client = (UpdateClient)Activator.CreateInstance(typeof(UpdateClient), BindingFlags.Instance | BindingFlags.NonPublic,
            null, new object[] { "layout fixture", handler }, null)!;
        Field<UpdateClient>(parent, "_updateClient").Dispose();
        type.GetField("_updateClient", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(parent, client);
        parent.Opacity = 0;
        parent.ShowInTaskbar = false;
        parent.Size = parent.MinimumSize;
        parent.Show();
        var updates = Field<Button>(parent, "_updates");
        Pump(() => updates.Text == "Update available");
        Check(handler.Requests == 1 && updates.Visible && updates.Enabled && updates.Parent!.ClientRectangle.Contains(updates.Bounds),
            "The available update must fit in the minimum header.");
        using var dialog = (Form)Activator.CreateInstance(type.GetNestedType("UpdateDialog", BindingFlags.NonPublic)!, parent)!;
        dialog.Opacity = 0;
        dialog.ShowInTaskbar = false;
        dialog.Show(parent);
        var later = Field<Button>(dialog, "later");
        Pump(() => later.Visible);
        Check(handler.Requests == 2 && Field<CheckBox>(dialog, "automatic").Checked, "Manual check bypasses the daily timer.");
        Check(!Field<Button>(dialog, "download").Visible, "Unknown install must not be given an executable.");
        Call(dialog, "PresentOffer", new UpdateTarget(UpdatePackage.Setup,
            "Windows Setup  ·  Choose Repair to update this installation and retain your settings."));
        Call(dialog, "SetBusy", false);
        Application.DoEvents();
        Check(Field<Button>(dialog, "download").Visible && Field<CheckBox>(dialog, "backup").Checked,
            "Setup flow must offer a backup and require a download click.");
        foreach (Control control in Descendants<Control>(dialog).Where(c => c.Visible && c is Button or Label or CheckBox))
            Check(control.Parent!.ClientRectangle.Contains(control.Bounds), "Clipped update control " + control.Text);
        if (Environment.GetEnvironmentVariable("STARS_UPDATE_PREVIEW") is string preview)
        {
            using var image = new Bitmap(dialog.Width, dialog.Height);
            dialog.DrawToBitmap(image, new Rectangle(Point.Empty, image.Size));
            image.Save(preview, System.Drawing.Imaging.ImageFormat.Png);
        }
        Field<Button>(dialog, "page").PerformClick();
        Check(opened.Count == 1 && opened[0].FileName == StableRelease.ReleasePage + "/tag/v" + next, "Release page host must be fixed.");
        Field<Button>(dialog, "skip").PerformClick();
        Check(updates.Text == "Updates" && UpdatePreferences.Load(Path.Combine(directory, "Updates", "stable.json"), true)
            .Skipped == next, "Skip must persist and remove the header alert.");
        parent.Close();

        static void Pump(Func<bool> done)
        {
            var wait = Stopwatch.StartNew();
            while (!done() && wait.Elapsed.TotalSeconds < 5) Application.DoEvents();
            Check(done(), "Update dialog did not finish checking.");
        }
    }
}
