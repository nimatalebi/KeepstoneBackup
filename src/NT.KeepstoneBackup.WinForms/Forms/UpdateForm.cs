using System.Diagnostics;
using NT.KeepstoneBackup.Core;
using NT.KeepstoneBackup.Core.Monitoring;
using NT.KeepstoneBackup.Core.Updates;
using NT.KeepstoneBackup.WinForms.Infrastructure;

namespace NT.KeepstoneBackup.WinForms.Forms;

/// <summary>Shows a newer release and installs it after checking its checksum and code signature.</summary>
internal sealed class UpdateForm : Form
{
    private readonly ReleaseInfo _release;
    private readonly Label _status = new() { AutoSize = true, ForeColor = SystemColors.GrayText };
    private readonly Button _install;
    private readonly Button _later;
    private readonly ProgressBar _progress = new() { Visible = false, Height = 8 };
    private CancellationTokenSource? _download;

    public UpdateForm(ReleaseInfo release)
    {
        Localizer.Attach(this);
        _release = release;
        Text = "KeepstoneBackup update";
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(590, 410);
        MinimizeBox = false;
        MaximizeBox = false;

        var grid = Ui.Form();
        grid.Row(null, new Label
        {
            Text = ManagerStyle.T($"KeepstoneBackup {release.Version} is available (you have {KeepstoneBackupInfo.Version}).",
                $"نسخهٔ {release.Version} آمادهٔ نصب است. نسخهٔ فعلی شما {KeepstoneBackupInfo.Version} است."),
            AutoSize = true,
            Font = new Font(Font, FontStyle.Bold),
        });
        grid.Row(null, new TextBox
        {
            Text = string.IsNullOrWhiteSpace(release.Notes) ? "No release notes." : release.Notes.Replace("\n", Environment.NewLine),
            Multiline = true,
            ReadOnly = true,
            TabStop = false,
            ScrollBars = ScrollBars.Vertical,
        }, height: 220);
        grid.Row(null, new Label { AutoSize = true, Text = ManagerStyle.T(
            "Installation closes Manager and restarts the service. Wait for active backups to finish.",
            "نصب، برنامه را می‌بندد و سرویس را راه‌اندازی مجدد می‌کند. ابتدا صبر کنید تا بکاپ‌ها تمام شوند.") });
        grid.Row(null, _progress, height: 18);
        grid.Row(null, _status);
        FormClosing += (_, _) => _download?.Cancel();
        _install = Ui.Button("Download and install", async (_, _) => await InstallAsync(), 170);
        _later = Ui.Button("Later", (_, _) => Close());
        grid.Row(null, Ui.Buttons(
            _install,
            Ui.Button("Release page", (_, _) => Links.Open(this, release.PageUrl), 120),
            _later));
        grid.Fill();
        Controls.Add(grid);
    }

    private async Task InstallAsync()
    {
        using var download = new CancellationTokenSource(TimeSpan.FromMinutes(30));
        _download = download;
        _progress.Value = 0;
        _progress.Visible = true;
        _install.Enabled = false;
        _later.Text = Localizer.T("Cancel");
        string? folder = null;
        bool launched = false;
        try
        {
            folder = Directory.CreateTempSubdirectory("keepstonebackup-update-").FullName;
            var progress = new Progress<string>(text =>
            {
                if (_download == download)
                    _status.Text = ManagerStyle.T(text, text.Contains("checksums", StringComparison.Ordinal)
                        ? "در حال دریافت فهرست صحت فایل‌ها..." : "در حال دریافت فایل نصب...");
            });
            var percent = new Progress<int>(value =>
            {
                if (_download == download) _progress.Value = value;
            });
            var installer = await UpdateChecker.DownloadAsync(SharedHttp.Client, _release, folder, progress, download.Token, percent);
            download.Token.ThrowIfCancellationRequested();
            _status.Text = ManagerStyle.T("Checksum verified. Checking the code signature...", "صحت فایل تأیید شد. در حال بررسی امضا...");

            var signature = Authenticode.Verify(installer);
            var currentSigner = Authenticode.CurrentSigner();
            if (signature.Signed && !signature.Trusted)
            {
                File.Delete(installer);
                throw new InvalidOperationException("The installer's code signature is not valid. It was not installed.");
            }

            if (currentSigner is not null && signature.Subject != currentSigner)
            {
                File.Delete(installer);
                throw new InvalidOperationException($"The installer is signed by '{signature.Subject ?? "nobody"}', not by the publisher of this version ('{currentSigner}'). It was not installed.");
            }

            if (!signature.Signed && !Dialogs.Confirm(this,
                    "This installer is not code-signed. Its SHA-256 matches the checksum published with the release, but the " +
                    "release itself is not signed.\n\nInstall it anyway?"))
            {
                _status.Text = "Cancelled.";
                return;
            }

            var service = await Core.Ipc.KeepstoneBackupPipe.SendAsync(
                new Core.Ipc.PipeRequest { Command = "status" }, TimeSpan.FromSeconds(2));
            download.Token.ThrowIfCancellationRequested();
            if (service?.Running.Any() == true)
            {
                _status.Text = ManagerStyle.T("Wait for active jobs to finish and try again.",
                    "پس از پایان جاب‌های در حال اجرا دوباره تلاش کنید.");
                return;
            }

            // The installer upgrades in place and restarts the service; this window closes first.
            download.Token.ThrowIfCancellationRequested();
            using var process = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "msiexec.exe"))
            {
                ArgumentList = { "/i", installer, "/passive", "/norestart" },
                UseShellExecute = true,
                Verb = "runas",
            }) ?? throw new InvalidOperationException("Windows Installer could not start.");
            launched = true;
            Application.Exit();
        }
        catch (Exception ex)
        {
            if (IsDisposed || !Visible) return;
            _status.Text = string.Empty;
            Dialogs.Error(this, ex.Message);
        }
        finally
        {
            if (!launched && folder is not null)
            {
                try
                {
                    if (_release.InstallerName is { } name)
                        File.Delete(Path.Combine(folder, Path.GetFileName(name)));
                    Directory.Delete(folder);
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
            _download = null;
            if (!IsDisposed)
            {
                _progress.Visible = false;
                _later.Text = Localizer.T("Later");
                _install.Enabled = true;
            }
        }
    }
}
