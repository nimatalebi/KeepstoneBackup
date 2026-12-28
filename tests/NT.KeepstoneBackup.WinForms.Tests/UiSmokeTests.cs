using NT.KeepstoneBackup.Core;
using NT.KeepstoneBackup.Core.Configuration;
using NT.KeepstoneBackup.Core.Models;
using NT.KeepstoneBackup.WinForms.Forms;
using NT.KeepstoneBackup.WinForms.Infrastructure;

namespace NT.KeepstoneBackup.WinForms.Tests;

/// <summary>
/// Builds every main screen with realistic data, fails on any exception while creating, laying out or painting,
/// and saves screenshots (CI artifact "ui-screenshots") to review the layout.
/// </summary>
public class UiSmokeTests
{
    private static readonly string Screenshots = Path.Combine(AppContext.BaseDirectory, "screenshots");

    [Fact]
    public void Switch_repaints_the_entire_row() => RunOnSta(() =>
    {
        using var toggle = new ToggleSwitch { Size = new Size(420, 26), BackColor = Color.White, Text = "SMTP" };
        using var bitmap = new Bitmap(toggle.Width, toggle.Height);
        foreach (bool state in new[] { false, true })
        {
            toggle.Checked = state;
            toggle.DrawToBitmap(bitmap, toggle.ClientRectangle);
            Assert.Equal(Color.White.ToArgb(), bitmap.GetPixel(300, 12).ToArgb());
        }
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Update_dialog_renders(bool persian) => RunOnSta(() =>
    {
        Localizer.SetLanguage(persian);
        try
        {
            using var form = new UpdateForm(new Core.Updates.ReleaseInfo("2.0.0", "v2.0.0",
                KeepstoneBackupInfo.RepositoryUrl, "Release notes", false, null, null, null))
            { ShowInTaskbar = false, Opacity = 0 };
            form.Show();
            Capture(form, $"update-{persian}");
        }
        finally { Localizer.SetLanguage(false); }
    });

    private static void RunOnSta(Action action)
    {
        lock (Problems)
        {
            Problems.Clear();
        }

        Exception? error = null;
        var thread = new Thread(() =>
        {
            try
            {
                Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
                action();
            }
            catch (Exception ex)
            {
                error = ex;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (error is not null)
        {
            throw new InvalidOperationException("UI failed: " + error, error);
        }

        lock (Problems)
        {
            Assert.True(Problems.Count == 0, "Layout problems:\n" + string.Join("\n", Problems.Distinct()));
        }
    }

    private static readonly List<string> Problems = [];

    /// <summary>Finds layout problems a screenshot would show: clipped text, controls outside their parent, toolbar overflow.</summary>
    private static void Audit(Control root, string screen)
    {
        void Visit(Control control)
        {
            if (!control.Visible)
            {
                return;
            }

            var name = $"{screen}: {control.GetType().Name} '{control.Text?.Split('\n')[0]}'";
            if (control is Button { AutoSize: false } button && button.Text.Length > 0)
            {
                var needed = TextRenderer.MeasureText(button.Text, button.Font).Width + 12;
                if (needed > button.Width)
                {
                    Problems.Add($"{name}: text needs {needed}px, button is {button.Width}px");
                }
            }

            if (control is Label { AutoSize: false } label && label.Text.Length > 0 && label is not LinkLabel)
            {
                var size = TextRenderer.MeasureText(label.Text, label.Font, new Size(label.Width, 0), TextFormatFlags.WordBreak);
                if (size.Height > label.Height + 2)
                {
                    Problems.Add($"{name}: text needs {size.Height}px height, label is {label.Height}px");
                }
            }

            if (control.Parent is { } parent && parent is not ScrollableControl { AutoScroll: true } && parent is not TabControl
                && control.Width > 0 && (control.Right > parent.ClientSize.Width + 2 || control.Bottom > parent.ClientSize.Height + 2) && parent.ClientSize.Width > 0)
            {
                Problems.Add($"{name}: outside its parent ({control.Bounds} in {parent.ClientSize})");
            }

            if (control is ToolStrip strip)
            {
                foreach (ToolStripItem item in strip.Items)
                {
                    if (item.Visible && item.Placement == ToolStripItemPlacement.Overflow)
                    {
                        Problems.Add($"{screen}: toolbar item '{item.Text}' does not fit and moved to the overflow menu");
                    }
                }
            }

            foreach (Control child in control.Controls)
            {
                Visit(child);
            }
        }

        Visit(root);
    }

    private static void Capture(Control control, string name)
    {
        Directory.CreateDirectory(Screenshots);
        Application.DoEvents();
        lock (Problems)
        {
            Audit(control, name);
        }
        using var bitmap = new Bitmap(control.Width, control.Height);
        control.DrawToBitmap(bitmap, new Rectangle(Point.Empty, control.Size));
        bitmap.Save(Path.Combine(Screenshots, name + ".png"));
    }

    private static AppServices SeededServices()
    {
        var folder = Path.Combine(Path.GetTempPath(), "keepstonebackup-ui-" + Guid.NewGuid().ToString("N"));
        Environment.SetEnvironmentVariable(KeepstoneBackupPaths.DataDirectoryEnvironmentVariable, folder);
        var services = AppServices.Create();
        var ok = new BackupJob { Name = "Web site files", Schedule = { Kind = ScheduleKind.Daily }, Destinations = [new DestinationDefinition { Name = "NAS" }] };
        var failing = new BackupJob { Name = "SQL Server - accounting", Source = { Kind = SourceKind.SqlServer }, Destinations = [new DestinationDefinition { Name = "S3", Kind = DestinationKind.S3 }] };
        var disabled = new BackupJob { Name = "Old archive", Enabled = false };
        JobGroups.Create([ok, failing], "Production");
        foreach (var job in new[] { ok, failing, disabled })
        {
            services.Jobs.Save(job);
        }

        void Run(BackupJob job, RunStatus status, int hoursAgo, long size)
        {
            var run = new BackupRun { JobId = job.Id, JobName = job.Name, StartedAt = DateTimeOffset.UtcNow.AddHours(-hoursAgo), Trigger = RunTrigger.Schedule };
            services.Runs.Insert(run);
            run.Status = status;
            run.FinishedAt = run.StartedAt.AddMinutes(4);
            run.SizeBytes = size;
            run.Message = status == RunStatus.Failed ? "Upload to 'S3' failed: access denied." : "Backup stored on 1 destination(s).";
            run.Log = "Backup started.";
            services.Runs.Complete(run);
        }

        Run(ok, RunStatus.Succeeded, 30, 120_000_000);
        Run(ok, RunStatus.Succeeded, 6, 125_000_000);
        Run(failing, RunStatus.Failed, 2, 0);
        return services;
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Main_window_tabs_render(bool persian) => RunOnSta(() => Main_window_tabs_render_core(persian));

    private static void Main_window_tabs_render_core(bool persian)
    {
        {
            Localizer.SetLanguage(persian);
            try
            {
                var services = SeededServices();
                using var main = new MainForm(services) { ShowInTaskbar = false, Opacity = 0, Size = new Size(1280, 800), StartPosition = FormStartPosition.Manual, Location = new Point(0, 0) };
                main.Show();
                Assert.IsType<ToolStripButton>(main.Controls.OfType<MenuStrip>().Single().Items["CheckUpdates"]);
                var tabs = main.Controls.OfType<TabControl>().Single();
                tabs.SelectedTab = tabs.TabPages["Jobs"];
                var panel = tabs.SelectedTab!.Controls.OfType<Panel>().Single();
                var list = panel.Controls.OfType<ListView>().Single();
                var toolbar = panel.Controls.OfType<ToolStrip>().Single();
                var header = list.Items.Cast<ListViewItem>().Single(row => row.Tag is Guid);
                header.Selected = true;
                Assert.Contains(toolbar.Items.Cast<ToolStripItem>(), item => item.Text == Localizer.T("Edit group") && item.Enabled);
                var menu = toolbar.Items.OfType<ToolStripDropDownButton>().Single(item => item.Text == Localizer.T("Group"));
                menu.ShowDropDown();
                Assert.Contains(menu.DropDownItems.Cast<ToolStripItem>(), item => item.Text == Localizer.T("Retry failed"));
                menu.HideDropDown();
                header.Selected = false;
                foreach (var row in list.Items.Cast<ListViewItem>().Where(r => r.Tag is BackupJob).Take(2))
                    row.Selected = true;
                Assert.Contains(toolbar.Items.Cast<ToolStripItem>(), item => item.Text == Localizer.T("Edit selected") && item.Enabled);
                list.SelectedItems.Clear();
                var filters = panel.Controls.OfType<FlowLayoutPanel>().Single().Controls.OfType<Button>().ToArray();
                filters[1].PerformClick();
                Assert.Single(list.Items.Cast<ListViewItem>());
                Assert.Equal("SQL Server - accounting", ((BackupJob)list.Items[0].Tag!).Name);
                filters[0].PerformClick();
                Assert.Equal(4, list.Items.Count);
                foreach (TabPage page in tabs.TabPages)
                {
                    tabs.SelectedTab = page;
                    Capture(main, $"main-{(persian ? "fa" : "en")}-{page.Name}");
                }

                main.Close();
            }
            finally
            {
                Localizer.SetLanguage(false);
            }
        }
    }

    [Fact]
    public void Main_window_empty_state_renders()
    {
        RunOnSta(() =>
        {
            var folder = Path.Combine(Path.GetTempPath(), "keepstonebackup-ui-" + Guid.NewGuid().ToString("N"));
            Environment.SetEnvironmentVariable(KeepstoneBackupPaths.DataDirectoryEnvironmentVariable, folder);
            using var main = new MainForm(AppServices.Create(), startInTray: true) { ShowInTaskbar = false, Opacity = 0, Size = new Size(1100, 700) };
            main.Show();
            Capture(main, "main-empty");
            main.Close();
        });
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Groups_and_review_render(bool persian) => RunOnSta(() =>
    {
        Localizer.SetLanguage(persian);
        try
        {
            var services = SeededServices();
            var jobs = BatchJobs.Create(new BatchOptions
            {
                Kind = BatchKind.SqlServerDatabases, ConnectionString = "Server=localhost",
                Items = [new("Orders", "Orders"), new("Reports", "Reports")]
            }).ToList();
            using var editor = new JobEditorForm(JobGroups.Defaults(jobs[0]), services.Destinations, jobs, jobs, true)
                { ShowInTaskbar = false, Opacity = 0 };
            editor.Show();
            Capture(editor, $"group-{persian}");
            using var review = new FieldReviewForm(jobs, JobGroups.Fields(jobs), [JobField.OnFailure], true, jobs[0], 15)
                { ShowInTaskbar = false, Opacity = 0 };
            review.Show();
            Assert.Equal([JobField.OnFailure], review.Selected);
            Capture(review, $"review-{persian}");
            using var database = new DatabaseMembersForm(jobs) { ShowInTaskbar = false, Opacity = 0 };
            database.Show();
            Capture(database, $"members-{persian}");
            using var export = new LatestBackupForm(services, services.Jobs.GetAll().Take(2).ToList(), _ => true)
                { ShowInTaskbar = false, Opacity = 0 };
            export.Show();
            Assert.Equal(2, export.Controls.OfType<CheckedListBox>().Single().CheckedItems.Count);
            Capture(export, $"export-{persian}");
            export.ShowProgress(new(2, 2, "Web site files", Core.Engine.ExportPhase.WritingZip, null, 67108864, 104857600));
            var bar = export.Controls.OfType<Panel>().SelectMany(p => p.Controls.OfType<ProgressBar>()).Single();
            Assert.True(bar.Visible);
            Assert.Equal(64, bar.Value);
            Capture(export, $"export-progress-{persian}");
        }
        finally { Localizer.SetLanguage(false); }
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Review_applies_only_the_notification_change(bool groupMode) => RunOnSta(() =>
    {
        Localizer.SetLanguage(false);
        var services = SeededServices();
        var jobs = BatchJobs.Create(new BatchOptions
        {
            Kind = BatchKind.MongoDbDatabases,
            ConnectionString = "mongodb://localhost:27017",
            Destinations = [new DestinationDefinition { Name = "Google Drive", Kind = DestinationKind.GoogleDrive }],
            Items = Enumerable.Range(1, 5).Select(i => new BatchItem($"db{i}", $"db{i}")).ToList()
        });
        using var editor = new JobEditorForm(groupMode ? JobGroups.Defaults(jobs[0]) : jobs[0],
            services.Destinations, jobs, jobs, groupMode) { ShowInTaskbar = false, Opacity = 0 };
        JobField[] reviewed = [];
        using var timer = new System.Windows.Forms.Timer { Interval = 50 };
        var ticks = 0;
        editor.Shown += (_, _) =>
        {
            var tabs = editor.Controls.OfType<TabControl>().Single();
            tabs.SelectedTab = tabs.TabPages["Notifications"];
            var check = tabs.SelectedTab!.Controls.OfType<TableLayoutPanel>().Single().Controls
                .OfType<CheckBox>().Single(c => c.Text == "On failure");
            check.Checked = false;
            timer.Tick += (_, _) =>
            {
                if (++ticks > 80) throw new TimeoutException("Review did not open.");
                if (Application.OpenForms.OfType<FieldReviewForm>().FirstOrDefault() is not { } review) return;
                timer.Stop();
                reviewed = review.Selected;
                review.AcceptButton!.PerformClick();
            };
            timer.Start();
            editor.AcceptButton!.PerformClick();
        };
        Assert.Equal(DialogResult.OK, editor.ShowDialog());
        Assert.Equal([JobField.OnFailure], reviewed);
        Assert.Equal(5, editor.ResultJobs.Count);
        Assert.All(editor.ResultJobs, job => Assert.False(job.Notifications.OnFailure));
        Assert.All(jobs, job => Assert.True(job.Notifications.OnFailure));
        Assert.Equal(jobs.Select(j => j.Schedule.TimeOfDay), editor.ResultJobs.Select(j => j.Schedule.TimeOfDay));
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Job_editor_tabs_render(bool persian)
    {
        RunOnSta(() =>
        {
            Localizer.SetLanguage(persian);
            try
            {
                var services = SeededServices();
                using var editor = new JobEditorForm(new BackupJob { Name = "New job" }, services.Destinations, services.Jobs.GetAll()) { ShowInTaskbar = false, Opacity = 0 };
                editor.Show();
                var tabs = editor.Controls.OfType<TabControl>().Single();
                var links = editor.Controls.OfType<Panel>().Single(panel => panel.GetType() == typeof(Panel)).Controls.OfType<Button>().ToArray();
                Assert.Equal(tabs.TabCount, links.Length);
                var fields = Descendants(tabs.TabPages["General"]!).OfType<TextBox>().ToList();
                var name = fields.Single(f => f.Text == "New job");
                name.Focus();
                name.SelectAll();
                name.SelectedText = persian ? "بکاپ فروشگاه" : "Store backup";
                Assert.Equal(persian ? "بکاپ فروشگاه" : "Store backup", name.Text);
                Assert.Equal(BorderStyle.None, name.BorderStyle);
                Assert.True(name.Focused);
                foreach (TabPage page in tabs.TabPages)
                {
                    links[tabs.TabPages.IndexOf(page)].PerformClick();
                    Assert.Same(page, tabs.SelectedTab);
                    Capture(editor, (persian ? "job-fa-" : "job-editor-") + page.Name.Replace(' ', '-').Replace("&", "and"));
                }

                editor.Close();
            }
            finally { Localizer.SetLanguage(false); }

        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Destination_editor_renders_every_type_with_its_guide(bool persian)
    {
        RunOnSta(() =>
        {
            Localizer.SetLanguage(persian);
            try
            {
                foreach (var kind in Enum.GetValues<DestinationKind>())
                {
                    using var editor = new DestinationEditorForm(new DestinationDefinition { Name = kind.ToString(), Kind = kind }, new NT.KeepstoneBackup.Core.Destinations.DestinationFactory())
                    {
                        ShowInTaskbar = false,
                        Opacity = 0,
                    };
                    editor.Show();
                    Capture(editor, $"destination-{(persian ? "fa" : "en")}-{kind}");
                    editor.Close();
                }
            }
            finally
            {
                Localizer.SetLanguage(false);
            }
        });
    }

    [Fact]
    public void Channel_editor_renders_every_kind_with_its_guide()
    {
        RunOnSta(() =>
        {
            foreach (var kind in Enum.GetValues<NotificationChannelKind>())
            {
                using var editor = new ChannelEditorForm(new NotificationChannel { Name = kind.ToString(), Kind = kind }) { ShowInTaskbar = false, Opacity = 0 };
                editor.Show();
                Capture(editor, $"channel-{kind}");
                editor.Close();
            }
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Batch_setup_renders_for_every_kind(bool persian)
    {
        RunOnSta(() =>
        {
            Localizer.SetLanguage(persian);
            try
            {
                var services = SeededServices();
                using var wizard = new BatchSetupForm(services.Jobs.GetAll(), services.Destinations) { ShowInTaskbar = false, Opacity = 0 };
                wizard.Show();
                foreach (var radio in wizard.Controls.OfType<TableLayoutPanel>().SelectMany(Descendants).OfType<RadioButton>().ToList())
                {
                    radio.Checked = true;
                    Capture(wizard, $"batch-{(persian ? "fa" : "en")}-{radio.Text.Split(' ')[0]}");
                }

                wizard.Close();
            }
            finally
            {
                Localizer.SetLanguage(false);
            }
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Template_gallery_renders_every_category(bool persian)
    {
        RunOnSta(() =>
        {
            Localizer.SetLanguage(persian);
            try
            {
                using var gallery = new TemplateGalleryForm { ShowInTaskbar = false, Opacity = 0 };
                gallery.Show();
                var cards = Descendants(gallery).OfType<TemplateCard>().ToList();
                Assert.Equal(NT.KeepstoneBackup.Core.Configuration.JobTemplate.All.Count + 1, cards.Count);
                Assert.All(cards, card => Assert.False(string.IsNullOrWhiteSpace(card.Text)));
                var language = persian ? "fa" : "en";
                Capture(gallery, $"gallery-{language}-all");
                var categories = Descendants(gallery).OfType<RadioButton>().ToList();
                for (var i = 1; i < categories.Count; i++)
                {
                    categories[i].Checked = true;
                    Capture(gallery, $"gallery-{language}-{i}");
                }

                gallery.Close();

                using var welcome = new WelcomeForm(serviceInstalled: false) { ShowInTaskbar = false, Opacity = 0 };
                welcome.Show();
                Capture(welcome, $"welcome-{language}");
                welcome.Close();
            }
            finally
            {
                Localizer.SetLanguage(false);
            }
        });
    }

    private static IEnumerable<Control> Descendants(Control control) =>
        control.Controls.Cast<Control>().SelectMany(c => new[] { c }.Concat(Descendants(c)));
}
