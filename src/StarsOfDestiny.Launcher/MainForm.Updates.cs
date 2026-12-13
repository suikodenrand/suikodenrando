using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using StarsOfDestiny.Launcher.Core;
using StarsOfDestiny.Launcher.Core.Updates;

namespace StarsOfDestiny.Launcher;

internal sealed partial class MainForm
{
    private static readonly Version LauncherVersion = new(typeof(MainForm).Assembly.GetName().Version!.ToString(3));
    private readonly Button _updates = Button("Updates");
    private readonly UpdateClient _updateClient = new(typeof(MainForm).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
        .SingleOrDefault(a => a.Key == "StarsOfDestiny.UpdatePublicKey")?.Value);
    private readonly CancellationTokenSource _updateLifetime = new();
    private UpdatePreferences _updatePreferences = new(false);
    private string UpdateDirectory => Path.Combine(_profilePreferenceDirectory, "Updates");
    private string PreferencesFile => Path.Combine(UpdateDirectory, _updateClient.TrustedBuild ? "stable.json" : "development.json");
    private Task<StableRelease>? _checking;
    private UpdateClient.VerifiedDownload? _confirmedSetup;

    private void ConfigureUpdates()
    {
        _updates.AccessibleDescription = "Check GitHub for stable releases and manage automatic update checks.";
        _updates.Click += (_, _) => ShowUpdates();
        Disposed += DisposeUpdates;
        void DisposeUpdates(object? sender, EventArgs e)
        {
            Disposed -= DisposeUpdates;
            _updateLifetime.Cancel();
            _updateClient.Dispose();
            _updateLifetime.Dispose();
        }
        Shown += async (_, _) =>
        {
            if (Previewing) return;
            try
            {
                _updatePreferences = UpdatePreferences.Load(PreferencesFile, _updateClient.TrustedBuild);
                RefreshUpdateButton();
                await CheckPreviousUpdateAsync();
                if (IsDisposed) return;
                if (_updatePreferences.Due(DateTimeOffset.UtcNow))
                {
                    // Throttle failed attempts too, including offline and rate-limited starts.
                    SaveUpdatePreferences(_updatePreferences with { LastCheck = DateTimeOffset.UtcNow });
                    await CheckLatestAsync(_updateLifetime.Token);
                }
            }
            catch (Exception) { /* An offline check must never interrupt play. */ }
        };
    }

    private void RefreshUpdateButton()
    {
        bool available = _updatePreferences.Notify(LauncherVersion, DateTimeOffset.UtcNow);
        _updates.Text = available ? "Update available" : "Updates";
        _updates.BackColor = available ? Palette.Emphasis : Palette.Header;
        _updates.ForeColor = available ? Palette.OnAccent : System.Drawing.Color.White;
        _updates.AccessibleName = available ? "Update available, version " + _updatePreferences.Latest : "Updates";
    }

    private void SaveUpdatePreferences(UpdatePreferences next)
    {
        next.Save(PreferencesFile);
        _updatePreferences = next;
        RefreshUpdateButton();
    }

    private async Task<StableRelease> CheckLatestAsync(CancellationToken cancel)
    {
        // Join a pending startup request if the user opens Updates immediately.
        if (_checking == null || _checking.IsCompleted)
            _checking = _updateClient.LatestAsync(_updateLifetime.Token);
        var release = await _checking.WaitAsync(cancel);
        if (!IsDisposed)
        {
            try { SaveUpdatePreferences(_updatePreferences.Checked(release.Version, DateTimeOffset.UtcNow)); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                _updatePreferences = _updatePreferences.Checked(release.Version, DateTimeOffset.UtcNow);
                RefreshUpdateButton();
            }
        }
        return release;
    }

    private void ShowUpdates()
    {
        if (Previewing) return;
        using var dialog = new UpdateDialog(this);
        if (dialog.ShowDialog(this) != DialogResult.OK || dialog.ConfirmedSetup == null) return;
        _confirmedSetup = dialog.ConfirmedSetup;
        Close();
        if (!IsDisposed) _confirmedSetup = null; // FormClosing was cancelled.
    }

    private void RequireReadyForUpdate()
    {
        _advanced?.EndEdit();
        if (_editor != null || _workspace?.IsDirty == true || _selections.Values.Any(p => p.IsDirty) ||
            _openProfiles.Values.Any(p => p.IsDirty))
            throw new InvalidOperationException("Apply your pending changes and close any open tools before updating.");
        UpdateTarget.RequireClosed();
    }

    private string PendingUpdateFile => Path.Combine(UpdateDirectory, "pending-" +
        Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
            System.Text.Encoding.UTF8.GetBytes(_gameFolder!.ToUpperInvariant()))) + ".txt");

    // The normal message loop must finish first. No startup path ever executes a pending file.
    internal void StartConfirmedUpdate()
    {
        if (_confirmedSetup is not { } update || _gameFolder == null) return;
        try
        {
            UpdateTarget.RequireClosed();
            UpdateTarget.ValidateGame(_gameFolder);
            UpdateTarget.ValidateReceipt(_gameFolder, UpdatePackage.Setup, LauncherVersion);
            update.StartSetup(_gameFolder, _openWithShell);
            string pending = PendingUpdateFile;
            if (!File.Exists(pending)) File.WriteAllText(pending, update.Version.ToString());
        }
        catch (Exception error)
        {
            MessageBox.Show(error.Message + "\n\nCheck setup before playing. Your download is in\n" +
                Path.GetDirectoryName(update.Path), AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private async Task CheckPreviousUpdateAsync()
    {
        if (IsDisposed || _gameFolder == null || !File.Exists(PendingUpdateFile)) return;
        string game = _gameFolder;
        string path = PendingUpdateFile;
        if (new FileInfo(path).Length > 64 || !Version.TryParse(File.ReadAllText(path), out var expected)) return;
        string message;
        try
        {
            await Task.Run(() => UpdateTarget.ValidateReceipt(game, UpdatePackage.Setup, LauncherVersion));
            message = LauncherVersion >= expected ? $"Updated to {LauncherVersion}. Installed files verified."
                : $"Setup did not complete. Still running {LauncherVersion}.";
        }
        catch (Exception) { message = "Update incomplete. Check Updates or run Repair before playing."; }
        if (IsDisposed || game != _gameFolder) return;
        _status.Text = message;
        File.Delete(path);
    }
}
