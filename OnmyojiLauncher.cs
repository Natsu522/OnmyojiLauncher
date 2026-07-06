using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

internal static class Program
{
    private const int DefaultCount = 3;
    private const int FixedChromeHeight = 31;

    private static readonly Rect[] DefaultLayout2 =
    {
        new Rect(-11, 0, 869, 520),
        new Rect(845, 0, 869, 520),
    };

    private static readonly Rect[] DefaultLayout3 =
    {
        new Rect(-11, 0, 869, 520),
        new Rect(845, 0, 869, 520),
        new Rect(-11, 510, 763, 460),
    };

    [STAThread]
    private static void Main(string[] args)
    {
        DpiHelper.EnableDpiAwareness();
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);

        AppConfig config = AppConfig.Load();

        if (!config.HasValidGamePath())
        {
            if (SettingsForm.ShowSettings(config, true) != DialogResult.OK || !config.HasValidGamePath())
            {
                return;
            }

            config.Save();
        }

        int count = ParseCount(args, config);

        if (count == 0)
        {
            return;
        }

        config.LastCount = count;
        config.Save();

        List<Process> processes = StartMissingWindows(config, count);

        if (processes.Count == 0)
        {
            MessageBox.Show(
                "\u672a\u80fd\u542f\u52a8\u6216\u627e\u5230\u6e38\u620f\u7a97\u53e3\u3002",
                "\u9634\u9633\u5e08\u591a\u5f00",
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning);
            return;
        }

        using (var context = new OnmyojiContext(config, processes, count))
        {
            Application.Run(context);
        }
    }

    private static int ParseCount(string[] args, AppConfig config)
    {
        int count;

        if (args.Length > 0 && int.TryParse(args[0], out count) && count >= 1 && count <= 3)
        {
            return count;
        }

        return CountDialog.ShowDialogAndGetCount(config);
    }

    private static List<Process> StartMissingWindows(AppConfig config, int count)
    {
        string gameExePath = config.GetGameExePath();
        string processName = Path.GetFileNameWithoutExtension(gameExePath);

        var existing = Process.GetProcessesByName(processName)
            .Where(process => process.MainWindowHandle != IntPtr.Zero)
            .OrderBy(process => process.StartTime)
            .Take(count)
            .ToList();

        var processes = new List<Process>(existing);

        for (int i = existing.Count; i < count; i++)
        {
            Process process = Process.Start(new ProcessStartInfo
            {
                FileName = gameExePath,
                WorkingDirectory = config.GameDirectory,
                UseShellExecute = false,
            });

            if (process != null)
            {
                processes.Add(process);
            }

            System.Threading.Thread.Sleep(800);
        }

        DateTime deadline = DateTime.Now.AddSeconds(60);

        while (DateTime.Now < deadline)
        {
            RefreshProcesses(processes);

            if (processes.Count(process => process.MainWindowHandle != IntPtr.Zero) >= count)
            {
                break;
            }

            System.Threading.Thread.Sleep(500);
        }

        return processes
            .Where(process => process.MainWindowHandle != IntPtr.Zero)
            .OrderBy(process => process.StartTime)
            .Take(count)
            .ToList();
    }

    private static void RefreshProcesses(IEnumerable<Process> processes)
    {
        foreach (Process process in processes)
        {
            try
            {
                process.Refresh();
            }
            catch
            {
            }
        }
    }

    private sealed class AppConfig
    {
        public string GameDirectory;
        public string IconPath;
        public int HotKeyModifiers;
        public Keys HotKeyKey;
        public int LastCount;
        public Rect[] Layout2;
        public Rect[] Layout3;

        public static AppConfig Load()
        {
            var config = new AppConfig
            {
                GameDirectory = string.Empty,
                IconPath = string.Empty,
                HotKeyModifiers = HotKeyWindow.ModAlt,
                HotKeyKey = Keys.F,
                LastCount = DefaultCount,
                Layout2 = CopyLayout(DefaultLayout2),
                Layout3 = CopyLayout(DefaultLayout3),
            };

            string path = GetConfigPath();

            if (!File.Exists(path))
            {
                return config;
            }

            foreach (string rawLine in File.ReadAllLines(path))
            {
                string line = rawLine.Trim();

                if (line.Length == 0 || line.StartsWith("#") || line.StartsWith(";"))
                {
                    continue;
                }

                int equalsIndex = line.IndexOf('=');

                if (equalsIndex <= 0)
                {
                    continue;
                }

                string key = line.Substring(0, equalsIndex).Trim();
                string value = line.Substring(equalsIndex + 1).Trim();
                int number;

                if (key.Equals("GameDirectory", StringComparison.OrdinalIgnoreCase))
                {
                    config.GameDirectory = value;
                }
                else if (key.Equals("GameExePath", StringComparison.OrdinalIgnoreCase))
                {
                    config.GameDirectory = GetGameDirectoryFromExe(value);
                }
                else if (key.Equals("IconPath", StringComparison.OrdinalIgnoreCase))
                {
                    config.IconPath = value;
                }
                else if (key.Equals("HotKeyModifiers", StringComparison.OrdinalIgnoreCase) &&
                    int.TryParse(value, out number) &&
                    number > 0)
                {
                    config.HotKeyModifiers = number;
                }
                else if (key.Equals("HotKeyKey", StringComparison.OrdinalIgnoreCase))
                {
                    Keys parsedKey;

                    if (Enum.TryParse(value, true, out parsedKey))
                    {
                        config.HotKeyKey = parsedKey;
                    }
                }
                else if (key.Equals("LastCount", StringComparison.OrdinalIgnoreCase) &&
                    int.TryParse(value, out number) &&
                    number >= 1 &&
                    number <= 3)
                {
                    config.LastCount = number;
                }
                else if (key.Equals("Layout2", StringComparison.OrdinalIgnoreCase))
                {
                    Rect[] layout = Rect.ParseList(value, 2);

                    if (layout != null)
                    {
                        config.Layout2 = layout;
                    }
                }
                else if (key.Equals("Layout3", StringComparison.OrdinalIgnoreCase))
                {
                    Rect[] layout = Rect.ParseList(value, 3);

                    if (layout != null)
                    {
                        config.Layout3 = layout;
                    }
                }
            }

            return config;
        }

        public void Save()
        {
            string path = GetConfigPath();
            string directory = Path.GetDirectoryName(path);

            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            File.WriteAllLines(path, new[]
            {
                "# OnmyojiLauncher config",
                "GameDirectory=" + GameDirectory,
                "IconPath=" + IconPath,
                "HotKeyModifiers=" + HotKeyModifiers,
                "HotKeyKey=" + HotKeyKey,
                "LastCount=" + LastCount,
                "Layout2=" + Rect.FormatList(Layout2),
                "Layout3=" + Rect.FormatList(Layout3),
            });
        }

        public bool HasValidGamePath()
        {
            return !string.IsNullOrWhiteSpace(GameDirectory) &&
                Directory.Exists(GameDirectory) &&
                File.Exists(GetGameExePath());
        }

        public string GetGameExePath()
        {
            return Path.Combine(GameDirectory ?? string.Empty, "bin", "onmyoji.exe");
        }

        public string GetEffectiveIconPath()
        {
            if (!string.IsNullOrWhiteSpace(IconPath) && File.Exists(IconPath))
            {
                return IconPath;
            }

            if (!string.IsNullOrWhiteSpace(GameDirectory))
            {
                string defaultIcon = Path.Combine(GameDirectory, "icon.ico");

                if (File.Exists(defaultIcon))
                {
                    return defaultIcon;
                }
            }

            return string.Empty;
        }

        public Rect[] GetLayout(int count)
        {
            if (count == 2)
            {
                return Layout2;
            }

            if (count == 3)
            {
                return Layout3;
            }

            return new Rect[0];
        }

        public void SetLayout(int count, Rect[] layout)
        {
            if (count == 2 && layout.Length >= 2)
            {
                Layout2 = layout.Take(2).ToArray();
            }
            else if (count == 3 && layout.Length >= 3)
            {
                Layout3 = layout.Take(3).ToArray();
            }
        }

        public void ResetLayouts()
        {
            Layout2 = CopyLayout(DefaultLayout2);
            Layout3 = CopyLayout(DefaultLayout3);
        }

        public static string GetConfigPath()
        {
            return Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "OnmyojiLauncher",
                "config.ini");
        }

        private static string GetGameDirectoryFromExe(string gameExePath)
        {
            if (string.IsNullOrWhiteSpace(gameExePath))
            {
                return string.Empty;
            }

            string directory = Path.GetDirectoryName(gameExePath);

            if (string.IsNullOrWhiteSpace(directory))
            {
                return string.Empty;
            }

            if (Path.GetFileName(directory).Equals("bin", StringComparison.OrdinalIgnoreCase))
            {
                DirectoryInfo parent = Directory.GetParent(directory);
                return parent != null ? parent.FullName : directory;
            }

            return directory;
        }

        private static Rect[] CopyLayout(Rect[] source)
        {
            return source.Select(rect => new Rect(rect.X, rect.Y, rect.Width, rect.Height)).ToArray();
        }
    }

    private sealed class SettingsForm : Form
    {
        private readonly AppConfig config;
        private readonly TextBox gameDirectoryBox;
        private readonly TextBox iconPathBox;
        private readonly CheckBox altBox;
        private readonly CheckBox ctrlBox;
        private readonly CheckBox shiftBox;
        private readonly CheckBox winBox;
        private readonly ComboBox keyBox;
        private readonly NumericUpDown[,] layout2Boxes;
        private readonly NumericUpDown[,] layout3Boxes;
        private bool updatingLayoutValues;

        private SettingsForm(AppConfig config, bool firstRun)
        {
            this.config = config;
            layout2Boxes = new NumericUpDown[2, 4];
            layout3Boxes = new NumericUpDown[3, 4];

            Text = firstRun ? "\u9996\u6b21\u914d\u7f6e" : "\u8bbe\u7f6e";
            AutoScaleMode = AutoScaleMode.Dpi;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(700, 672);
            ShowInTaskbar = true;
            Icon = IconLoader.Load(config);

            var gameLabel = new Label
            {
                Text = "\u6e38\u620f\u76ee\u5f55\uff08\u7a0b\u5e8f\u4f1a\u81ea\u52a8\u4f7f\u7528\u76ee\u5f55\u4e0b\u7684 bin\\onmyoji.exe\uff09",
                Location = new Point(16, 18),
                Size = new Size(650, 22),
            };

            gameDirectoryBox = new TextBox
            {
                Text = config.GameDirectory,
                Location = new Point(18, 44),
                Size = new Size(546, 24),
            };

            var browseGameButton = new Button
            {
                Text = "\u6d4f\u89c8...",
                Location = new Point(574, 42),
                Size = new Size(92, 28),
            };
            browseGameButton.Click += delegate { BrowseGameDirectory(); };

            var iconLabel = new Label
            {
                Text = "\u56fe\u6807\uff08\u7559\u7a7a\u5219\u4f7f\u7528\u6e38\u620f\u76ee\u5f55\\icon.ico\uff09",
                Location = new Point(16, 84),
                Size = new Size(650, 22),
            };

            iconPathBox = new TextBox
            {
                Text = config.IconPath,
                Location = new Point(18, 110),
                Size = new Size(440, 24),
            };

            var browseIconButton = new Button
            {
                Text = "\u81ea\u5b9a\u4e49...",
                Location = new Point(468, 108),
                Size = new Size(92, 28),
            };
            browseIconButton.Click += delegate { BrowseIconPath(); };

            var clearIconButton = new Button
            {
                Text = "\u9ed8\u8ba4",
                Location = new Point(574, 108),
                Size = new Size(92, 28),
            };
            clearIconButton.Click += delegate { iconPathBox.Text = string.Empty; };

            var hotKeyGroup = new GroupBox
            {
                Text = "\u8001\u677f\u952e",
                Location = new Point(18, 152),
                Size = new Size(648, 82),
            };

            altBox = new CheckBox { Text = "Alt", Location = new Point(18, 34), Size = new Size(72, 24), Checked = (config.HotKeyModifiers & HotKeyWindow.ModAlt) != 0 };
            ctrlBox = new CheckBox { Text = "Ctrl", Location = new Point(104, 34), Size = new Size(78, 24), Checked = (config.HotKeyModifiers & HotKeyWindow.ModControl) != 0 };
            shiftBox = new CheckBox { Text = "Shift", Location = new Point(196, 34), Size = new Size(86, 24), Checked = (config.HotKeyModifiers & HotKeyWindow.ModShift) != 0 };
            winBox = new CheckBox { Text = "Win", Location = new Point(296, 34), Size = new Size(76, 24), Checked = (config.HotKeyModifiers & HotKeyWindow.ModWin) != 0 };
            keyBox = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                Location = new Point(392, 32),
                Size = new Size(96, 24),
            };
            FillKeyBox();
            keyBox.SelectedItem = config.HotKeyKey.ToString();

            if (keyBox.SelectedIndex < 0)
            {
                keyBox.SelectedItem = Keys.F.ToString();
            }

            hotKeyGroup.Controls.Add(altBox);
            hotKeyGroup.Controls.Add(ctrlBox);
            hotKeyGroup.Controls.Add(shiftBox);
            hotKeyGroup.Controls.Add(winBox);
            hotKeyGroup.Controls.Add(keyBox);

            var aspectRatioNote = new Label
            {
                Text = "\u63d0\u793a\uff1a\u6a21\u62df\u5668\u56fa\u5b9a\u6e38\u620f\u753b\u9762\u4e3a 16:9\uff0c\u8c03\u6574\u5bbd\u6216\u9ad8\u65f6\u4f1a\u81ea\u52a8\u8054\u52a8\u53e6\u4e00\u9879\u3002",
                Location = new Point(24, 238),
                Size = new Size(640, 24),
            };

            GroupBox layout2Group = CreateLayoutGroup("\u53cc\u5f00\u5e03\u5c40", new Point(18, 270), 2, layout2Boxes, config.Layout2);
            GroupBox layout3Group = CreateLayoutGroup("\u4e09\u5f00\u5e03\u5c40", new Point(18, 416), 3, layout3Boxes, config.Layout3);

            var resetButton = new Button
            {
                Text = "\u6062\u590d\u9ed8\u8ba4\u5e03\u5c40",
                Location = new Point(18, 622),
                Size = new Size(138, 32),
            };
            resetButton.Click += delegate
            {
                config.ResetLayouts();
                FillLayoutBoxes(layout2Boxes, config.Layout2);
                FillLayoutBoxes(layout3Boxes, config.Layout3);
            };

            var okButton = new Button
            {
                Text = "\u4fdd\u5b58",
                Location = new Point(486, 622),
                Size = new Size(82, 32),
            };
            okButton.Click += delegate { SaveAndClose(); };

            var cancelButton = new Button
            {
                Text = "\u53d6\u6d88",
                Location = new Point(584, 622),
                Size = new Size(82, 32),
            };
            cancelButton.Click += delegate
            {
                DialogResult = DialogResult.Cancel;
                Close();
            };

            Controls.Add(gameLabel);
            Controls.Add(gameDirectoryBox);
            Controls.Add(browseGameButton);
            Controls.Add(iconLabel);
            Controls.Add(iconPathBox);
            Controls.Add(browseIconButton);
            Controls.Add(clearIconButton);
            Controls.Add(hotKeyGroup);
            Controls.Add(aspectRatioNote);
            Controls.Add(layout2Group);
            Controls.Add(layout3Group);
            Controls.Add(resetButton);
            Controls.Add(okButton);
            Controls.Add(cancelButton);
            AcceptButton = okButton;
            CancelButton = cancelButton;
        }

        public static DialogResult ShowSettings(AppConfig config, bool firstRun)
        {
            using (var form = new SettingsForm(config, firstRun))
            {
                return form.ShowDialog();
            }
        }

        private void FillKeyBox()
        {
            for (char key = 'A'; key <= 'Z'; key++)
            {
                keyBox.Items.Add(key.ToString());
            }

            for (int i = 1; i <= 12; i++)
            {
                keyBox.Items.Add("F" + i);
            }
        }

        private GroupBox CreateLayoutGroup(string title, Point location, int rows, NumericUpDown[,] boxes, Rect[] layout)
        {
            var group = new GroupBox
            {
                Text = title,
                Location = location,
                Size = new Size(648, rows == 2 ? 132 : 168),
            };

            string[] headers = { "X", "Y", "\u5bbd", "\u9ad8" };

            for (int col = 0; col < headers.Length; col++)
            {
                group.Controls.Add(new Label
                {
                    Text = headers[col],
                    Location = new Point(104 + col * 118, 30),
                    Size = new Size(82, 20),
                });
            }

            for (int row = 0; row < rows; row++)
            {
                group.Controls.Add(new Label
                {
                    Text = "\u7a97\u53e3 " + (row + 1),
                    Location = new Point(16, 58 + row * 36),
                    Size = new Size(68, 22),
                });

                for (int col = 0; col < 4; col++)
                {
                    boxes[row, col] = new NumericUpDown
                    {
                        Minimum = -20000,
                        Maximum = 20000,
                        Location = new Point(92 + col * 118, 56 + row * 36),
                        Size = new Size(94, 24),
                    };

                    int currentRow = row;
                    int currentCol = col;
                    boxes[row, col].ValueChanged += delegate { HandleLayoutValueChanged(boxes, currentRow, currentCol); };
                    group.Controls.Add(boxes[row, col]);
                }
            }

            FillLayoutBoxes(boxes, layout);
            return group;
        }

        private void FillLayoutBoxes(NumericUpDown[,] boxes, Rect[] layout)
        {
            updatingLayoutValues = true;

            try
            {
                for (int row = 0; row < boxes.GetLength(0); row++)
                {
                    Rect rect = layout[row];
                    boxes[row, 0].Value = rect.X;
                    boxes[row, 1].Value = rect.Y;
                    boxes[row, 2].Value = rect.Width;
                    boxes[row, 3].Value = rect.Height;
                }
            }
            finally
            {
                updatingLayoutValues = false;
            }
        }

        private void HandleLayoutValueChanged(NumericUpDown[,] boxes, int row, int col)
        {
            if (updatingLayoutValues || col < 2)
            {
                return;
            }

            updatingLayoutValues = true;

            try
            {
                if (col == 2)
                {
                    boxes[row, 3].Value = ClampNumericValue(boxes[row, 3], CalculateOuterHeightFromWidth(boxes[row, 2].Value));
                }
                else if (col == 3)
                {
                    boxes[row, 2].Value = ClampNumericValue(boxes[row, 2], CalculateOuterWidthFromHeight(boxes[row, 3].Value));
                }
            }
            finally
            {
                updatingLayoutValues = false;
            }
        }

        private static int CalculateOuterHeightFromWidth(decimal outerWidth)
        {
            return Math.Max(1, (int)Math.Round((double)outerWidth * 9.0 / 16.0 + FixedChromeHeight));
        }

        private static int CalculateOuterWidthFromHeight(decimal outerHeight)
        {
            double clientHeight = Math.Max(1, (double)outerHeight - FixedChromeHeight);
            return Math.Max(1, (int)Math.Round(clientHeight * 16.0 / 9.0));
        }

        private static decimal ClampNumericValue(NumericUpDown box, int value)
        {
            return Math.Min(box.Maximum, Math.Max(box.Minimum, value));
        }

        private static Rect[] ReadLayoutBoxes(NumericUpDown[,] boxes)
        {
            var layout = new List<Rect>();

            for (int row = 0; row < boxes.GetLength(0); row++)
            {
                layout.Add(new Rect(
                    (int)boxes[row, 0].Value,
                    (int)boxes[row, 1].Value,
                    Math.Max(1, (int)boxes[row, 2].Value),
                    Math.Max(1, (int)boxes[row, 3].Value)));
            }

            return layout.ToArray();
        }

        private void BrowseGameDirectory()
        {
            using (var dialog = new FolderBrowserDialog())
            {
                dialog.Description = "\u9009\u62e9\u9634\u9633\u5e08\u6e38\u620f\u76ee\u5f55\uff08\u5305\u542b bin\\onmyoji.exe\uff09";
                dialog.SelectedPath = Directory.Exists(gameDirectoryBox.Text) ? gameDirectoryBox.Text : string.Empty;

                if (dialog.ShowDialog() == DialogResult.OK)
                {
                    gameDirectoryBox.Text = dialog.SelectedPath;

                    string defaultIcon = Path.Combine(dialog.SelectedPath, "icon.ico");

                    if (File.Exists(defaultIcon) && string.IsNullOrWhiteSpace(iconPathBox.Text))
                    {
                        iconPathBox.Text = string.Empty;
                    }
                }
            }
        }

        private void BrowseIconPath()
        {
            using (var dialog = new OpenFileDialog())
            {
                dialog.Title = "\u9009\u62e9\u56fe\u6807";
                dialog.Filter = "Icon files (*.ico)|*.ico|All files (*.*)|*.*";

                if (!string.IsNullOrWhiteSpace(iconPathBox.Text) && File.Exists(iconPathBox.Text))
                {
                    dialog.InitialDirectory = Path.GetDirectoryName(iconPathBox.Text);
                }
                else if (Directory.Exists(gameDirectoryBox.Text))
                {
                    dialog.InitialDirectory = gameDirectoryBox.Text;
                }

                if (dialog.ShowDialog() == DialogResult.OK)
                {
                    iconPathBox.Text = dialog.FileName;
                }
            }
        }

        private void SaveAndClose()
        {
            string gameDirectory = gameDirectoryBox.Text.Trim();
            string gameExePath = Path.Combine(gameDirectory, "bin", "onmyoji.exe");

            if (!Directory.Exists(gameDirectory) || !File.Exists(gameExePath))
            {
                MessageBox.Show(
                    "\u8bf7\u9009\u62e9\u6709\u6548\u7684\u6e38\u620f\u76ee\u5f55\uff0c\u8be5\u76ee\u5f55\u4e0b\u5e94\u5305\u542b bin\\onmyoji.exe\u3002",
                    Text,
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
                return;
            }

            string iconPath = iconPathBox.Text.Trim();

            if (iconPath.Length > 0 && (!File.Exists(iconPath) || !Path.GetExtension(iconPath).Equals(".ico", StringComparison.OrdinalIgnoreCase)))
            {
                MessageBox.Show("\u8bf7\u9009\u62e9\u6709\u6548\u7684 .ico \u56fe\u6807\uff0c\u6216\u8005\u7559\u7a7a\u4f7f\u7528\u9ed8\u8ba4\u56fe\u6807\u3002", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            int modifiers = 0;
            modifiers |= altBox.Checked ? HotKeyWindow.ModAlt : 0;
            modifiers |= ctrlBox.Checked ? HotKeyWindow.ModControl : 0;
            modifiers |= shiftBox.Checked ? HotKeyWindow.ModShift : 0;
            modifiers |= winBox.Checked ? HotKeyWindow.ModWin : 0;

            if (modifiers == 0)
            {
                MessageBox.Show("\u8001\u677f\u952e\u81f3\u5c11\u9700\u8981\u9009\u62e9\u4e00\u4e2a\u4fee\u9970\u952e\u3002", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            Keys key;

            if (keyBox.SelectedItem == null || !Enum.TryParse(keyBox.SelectedItem.ToString(), true, out key))
            {
                MessageBox.Show("\u8bf7\u9009\u62e9\u6709\u6548\u7684\u8001\u677f\u952e\u6309\u952e\u3002", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            config.GameDirectory = gameDirectory;
            config.IconPath = iconPath;
            config.HotKeyModifiers = modifiers;
            config.HotKeyKey = key;
            config.Layout2 = ReadLayoutBoxes(layout2Boxes);
            config.Layout3 = ReadLayoutBoxes(layout3Boxes);
            config.Save();
            DialogResult = DialogResult.OK;
            Close();
        }
    }

    private sealed class CountDialog : Form
    {
        private readonly AppConfig config;
        private int selectedCount;

        private CountDialog(AppConfig config, int defaultCount)
        {
            this.config = config;
            Text = "\u9634\u9633\u5e08\u591a\u5f00";
            AutoScaleMode = AutoScaleMode.Dpi;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(344, 112);
            ShowInTaskbar = true;
            Icon = IconLoader.Load(config);

            var label = new Label
            {
                AutoSize = false,
                Text = "\u8bf7\u9009\u62e9\u8981\u5f00\u542f\u7684\u7a97\u53e3\u6570\u91cf",
                TextAlign = ContentAlignment.MiddleCenter,
                Location = new Point(16, 14),
                Size = new Size(310, 25),
            };

            Button oneButton = MakeModeButton("\u5355\u5f00", 1, new Point(20, 58));
            Button twoButton = MakeModeButton("\u53cc\u5f00", 2, new Point(98, 58));
            Button threeButton = MakeModeButton("\u4e09\u5f00", 3, new Point(176, 58));

            var settingsButton = new Button
            {
                Text = "\u8bbe\u7f6e",
                Location = new Point(254, 58),
                Size = new Size(66, 28),
                TabIndex = 3,
            };
            settingsButton.Click += delegate
            {
                if (SettingsForm.ShowSettings(config, false) == DialogResult.OK)
                {
                    config.Save();
                    Icon = IconLoader.Load(config);
                }
            };

            Controls.Add(label);
            Controls.Add(oneButton);
            Controls.Add(twoButton);
            Controls.Add(threeButton);
            Controls.Add(settingsButton);

            Button defaultButton = defaultCount == 1 ? oneButton : defaultCount == 2 ? twoButton : threeButton;
            AcceptButton = defaultButton;
            Shown += delegate { defaultButton.Focus(); };
        }

        public static int ShowDialogAndGetCount(AppConfig config)
        {
            using (var dialog = new CountDialog(config, config.LastCount))
            {
                return dialog.ShowDialog() == DialogResult.OK ? dialog.selectedCount : 0;
            }
        }

        private Button MakeModeButton(string text, int count, Point location)
        {
            var button = new Button
            {
                Text = text,
                Location = location,
                Size = new Size(66, 28),
                TabIndex = count - 1,
            };

            button.Click += delegate
            {
                selectedCount = count;
                DialogResult = DialogResult.OK;
                Close();
            };

            return button;
        }
    }

    private sealed class OnmyojiContext : ApplicationContext
    {
        private readonly AppConfig config;
        private readonly int count;
        private readonly List<int> processIds;
        private readonly Timer timer;
        private readonly Timer restoreTimer;
        private HotKeyWindow toggleHotKeyWindow;
        private readonly NotifyIcon notifyIcon;
        private List<IntPtr> handles;
        private List<IntPtr> hiddenHandles;
        private Dictionary<IntPtr, Rect> hiddenRects;
        private Dictionary<IntPtr, Rect> pendingRestoreRects;
        private bool hidden;

        public OnmyojiContext(AppConfig config, IEnumerable<Process> processes, int count)
        {
            this.config = config;
            this.count = count;
            processIds = processes.Select(process => process.Id).ToList();
            handles = processes
                .OrderBy(process => process.StartTime)
                .Take(count)
                .Select(process => process.MainWindowHandle)
                .Where(handle => handle != IntPtr.Zero)
                .ToList();
            hiddenHandles = new List<IntPtr>();
            hiddenRects = new Dictionary<IntPtr, Rect>();
            pendingRestoreRects = new Dictionary<IntPtr, Rect>();

            ApplyLayout();

            RegisterToggleHotKey();
            notifyIcon = CreateNotifyIcon();

            restoreTimer = new Timer { Interval = 400 };
            restoreTimer.Tick += delegate
            {
                restoreTimer.Stop();
                ReapplyPendingRestoreRects();
            };

            timer = new Timer { Interval = 2000 };
            timer.Tick += delegate
            {
                if (!processIds.Any(id => !IsProcessExited(id)))
                {
                    ExitThread();
                }
            };
            timer.Start();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                timer.Stop();
                timer.Dispose();
                restoreTimer.Stop();
                restoreTimer.Dispose();
                if (toggleHotKeyWindow != null)
                {
                    toggleHotKeyWindow.Dispose();
                }
                notifyIcon.Visible = false;
                notifyIcon.Dispose();
            }

            base.Dispose(disposing);
        }

        private NotifyIcon CreateNotifyIcon()
        {
            var menu = new ContextMenuStrip();
            string hotKeyText = HotKeyWindow.FormatHotKey(config.HotKeyModifiers, config.HotKeyKey);
            ToolStripMenuItem toggleItem = new ToolStripMenuItem("\u663e\u793a/\u9690\u85cf (" + hotKeyText + ")");
            ToolStripMenuItem saveLayoutItem = new ToolStripMenuItem("\u4fdd\u5b58\u5f53\u524d\u5e03\u5c40");
            ToolStripMenuItem settingsItem = new ToolStripMenuItem("\u8bbe\u7f6e...");
            ToolStripMenuItem exitItem = new ToolStripMenuItem("\u9000\u51fa\u542f\u52a8\u5668");

            toggleItem.Click += delegate { ToggleWindows(); };
            saveLayoutItem.Click += delegate { SaveCurrentLayout(); };
            settingsItem.Click += delegate
            {
                if (SettingsForm.ShowSettings(config, false) == DialogResult.OK)
                {
                    config.Save();
                    notifyIcon.Icon = IconLoader.Load(config);
                    RegisterToggleHotKey();
                    toggleItem.Text = "\u663e\u793a/\u9690\u85cf (" + HotKeyWindow.FormatHotKey(config.HotKeyModifiers, config.HotKeyKey) + ")";
                }
            };
            exitItem.Click += delegate { ExitThread(); };

            if (count == 1)
            {
                saveLayoutItem.Enabled = false;
            }

            menu.Items.Add(toggleItem);
            menu.Items.Add(saveLayoutItem);
            menu.Items.Add(settingsItem);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(exitItem);

            var icon = new NotifyIcon
            {
                Icon = IconLoader.Load(config),
                ContextMenuStrip = menu,
                Text = "\u9634\u9633\u5e08\u591a\u5f00",
                Visible = true,
            };

            icon.DoubleClick += delegate { ToggleWindows(); };
            return icon;
        }

        private void RegisterToggleHotKey()
        {
            if (toggleHotKeyWindow != null)
            {
                toggleHotKeyWindow.Dispose();
            }

            toggleHotKeyWindow = new HotKeyWindow(7057, config.HotKeyModifiers, (int)config.HotKeyKey, ToggleWindows);

            if (!toggleHotKeyWindow.Registered)
            {
                MessageBox.Show(
                    "\u8001\u677f\u952e " + HotKeyWindow.FormatHotKey(config.HotKeyModifiers, config.HotKeyKey) + " \u6ce8\u518c\u5931\u8d25\uff0c\u53ef\u80fd\u88ab\u5176\u4ed6\u8f6f\u4ef6\u5360\u7528\u3002",
                    "\u9634\u9633\u5e08\u591a\u5f00",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
            }
        }

        private void ToggleWindows()
        {
            handles = handles.Where(handle => handle != IntPtr.Zero && NativeMethods.IsWindow(handle)).ToList();

            if (handles.Count == 0)
            {
                ApplyLayout();
                handles = handles.Where(handle => handle != IntPtr.Zero && NativeMethods.IsWindow(handle)).ToList();
            }

            if (hidden)
            {
                foreach (IntPtr handle in hiddenHandles.Where(handle => handle != IntPtr.Zero && NativeMethods.IsWindow(handle)))
                {
                    NativeMethods.ShowWindow(handle, 8);

                    Rect rect;

                    if (hiddenRects.TryGetValue(handle, out rect))
                    {
                        NativeMethods.MoveWindow(handle, rect.X, rect.Y, rect.Width, rect.Height, true);
                    }
                }

                hiddenHandles.Clear();
                pendingRestoreRects = new Dictionary<IntPtr, Rect>(hiddenRects);
                hiddenRects.Clear();
                hidden = false;
                restoreTimer.Stop();
                restoreTimer.Start();
                return;
            }

            hiddenHandles = GetRelatedWindowHandles();
            hiddenRects = CaptureWindowRects(hiddenHandles);

            if (hiddenHandles.Count == 0)
            {
                return;
            }

            foreach (IntPtr handle in hiddenHandles)
            {
                NativeMethods.ShowWindow(handle, 0);
            }

            hidden = true;
        }

        private List<IntPtr> GetRelatedWindowHandles()
        {
            var relatedHandles = new List<IntPtr>();
            var seenHandles = new HashSet<IntPtr>();
            var trackedProcessIds = new HashSet<int>(processIds.Where(id => !IsProcessExited(id)));

            NativeMethods.EnumWindows(delegate(IntPtr windowHandle, IntPtr parameter)
            {
                int processId;
                NativeMethods.GetWindowThreadProcessId(windowHandle, out processId);

                if (!trackedProcessIds.Contains(processId) ||
                    !NativeMethods.IsWindow(windowHandle) ||
                    !NativeMethods.IsWindowVisible(windowHandle))
                {
                    return true;
                }

                if (seenHandles.Add(windowHandle))
                {
                    relatedHandles.Add(windowHandle);
                }

                return true;
            }, IntPtr.Zero);

            foreach (IntPtr handle in handles)
            {
                if (handle != IntPtr.Zero && NativeMethods.IsWindow(handle) && seenHandles.Add(handle))
                {
                    relatedHandles.Add(handle);
                }
            }

            return relatedHandles;
        }

        private static Dictionary<IntPtr, Rect> CaptureWindowRects(IEnumerable<IntPtr> targetHandles)
        {
            var result = new Dictionary<IntPtr, Rect>();

            foreach (IntPtr handle in targetHandles)
            {
                NativeMethods.RECT nativeRect;

                if (handle != IntPtr.Zero &&
                    NativeMethods.IsWindow(handle) &&
                    NativeMethods.GetWindowRect(handle, out nativeRect))
                {
                    result[handle] = new Rect(
                        nativeRect.Left,
                        nativeRect.Top,
                        nativeRect.Right - nativeRect.Left,
                        nativeRect.Bottom - nativeRect.Top);
                }
            }

            return result;
        }

        private void ReapplyPendingRestoreRects()
        {
            foreach (KeyValuePair<IntPtr, Rect> entry in pendingRestoreRects)
            {
                if (entry.Key != IntPtr.Zero && NativeMethods.IsWindow(entry.Key))
                {
                    NativeMethods.MoveWindow(entry.Key, entry.Value.X, entry.Value.Y, entry.Value.Width, entry.Value.Height, true);
                }
            }

            pendingRestoreRects.Clear();
        }

        private void ApplyLayout()
        {
            List<Process> liveProcesses = GetLiveProcesses();
            handles = liveProcesses.Select(process => process.MainWindowHandle).ToList();

            if (count == 1)
            {
                return;
            }

            Rect[] layout = config.GetLayout(count);

            for (int i = 0; i < Math.Min(Math.Min(count, liveProcesses.Count), layout.Length); i++)
            {
                IntPtr handle = liveProcesses[i].MainWindowHandle;
                Rect slot = layout[i];

                NativeMethods.ShowWindow(handle, 9);
                NativeMethods.MoveWindow(handle, slot.X, slot.Y, slot.Width, slot.Height, true);
            }
        }

        private void SaveCurrentLayout()
        {
            if (count == 1)
            {
                MessageBox.Show("\u5355\u5f00\u4e0d\u9700\u8981\u4fdd\u5b58\u5e03\u5c40\u3002", "\u9634\u9633\u5e08\u591a\u5f00", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            List<Process> liveProcesses = GetLiveProcesses();

            if (liveProcesses.Count < count)
            {
                MessageBox.Show("\u672a\u627e\u5230\u8db3\u591f\u7684\u6e38\u620f\u7a97\u53e3\u3002", "\u9634\u9633\u5e08\u591a\u5f00", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            var layout = new List<Rect>();

            foreach (Process process in liveProcesses.Take(count))
            {
                NativeMethods.RECT nativeRect;

                if (NativeMethods.GetWindowRect(process.MainWindowHandle, out nativeRect))
                {
                    layout.Add(new Rect(
                        nativeRect.Left,
                        nativeRect.Top,
                        nativeRect.Right - nativeRect.Left,
                        nativeRect.Bottom - nativeRect.Top));
                }
            }

            if (layout.Count < count)
            {
                MessageBox.Show("\u4fdd\u5b58\u5e03\u5c40\u5931\u8d25\u3002", "\u9634\u9633\u5e08\u591a\u5f00", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            config.SetLayout(count, layout.ToArray());
            config.Save();
            MessageBox.Show("\u5df2\u4fdd\u5b58\u5f53\u524d\u5e03\u5c40\u3002", "\u9634\u9633\u5e08\u591a\u5f00", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        private List<Process> GetLiveProcesses()
        {
            return processIds
                .Select(GetProcessById)
                .Where(process => process != null && process.MainWindowHandle != IntPtr.Zero)
                .OrderBy(process => process.StartTime)
                .Take(count)
                .ToList();
        }

        private static Process GetProcessById(int id)
        {
            try
            {
                Process process = Process.GetProcessById(id);
                process.Refresh();
                return process;
            }
            catch
            {
                return null;
            }
        }

        private static bool IsProcessExited(int id)
        {
            Process process = GetProcessById(id);
            return process == null || process.HasExited;
        }
    }

    private sealed class HotKeyWindow : NativeWindow, IDisposable
    {
        public const int ModAlt = 0x0001;
        public const int ModControl = 0x0002;
        public const int ModShift = 0x0004;
        public const int ModWin = 0x0008;
        private const int WmHotKey = 0x0312;
        private readonly int hotKeyId;
        private readonly Action callback;
        private bool registered;

        public HotKeyWindow(int hotKeyId, int modifiers, int virtualKey, Action callback)
        {
            this.hotKeyId = hotKeyId;
            this.callback = callback;
            CreateHandle(new CreateParams());
            registered = NativeMethods.RegisterHotKey(Handle, hotKeyId, modifiers, virtualKey);
        }

        public bool Registered
        {
            get { return registered; }
        }

        public static string FormatHotKey(int modifiers, Keys key)
        {
            var parts = new List<string>();

            if ((modifiers & ModControl) != 0)
            {
                parts.Add("Ctrl");
            }

            if ((modifiers & ModAlt) != 0)
            {
                parts.Add("Alt");
            }

            if ((modifiers & ModShift) != 0)
            {
                parts.Add("Shift");
            }

            if ((modifiers & ModWin) != 0)
            {
                parts.Add("Win");
            }

            parts.Add(key.ToString());
            return string.Join("+", parts.ToArray());
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WmHotKey && m.WParam.ToInt32() == hotKeyId && callback != null)
            {
                callback();
            }

            base.WndProc(ref m);
        }

        public void Dispose()
        {
            if (registered)
            {
                NativeMethods.UnregisterHotKey(Handle, hotKeyId);
                registered = false;
            }

            DestroyHandle();
        }
    }

    private struct Rect
    {
        public readonly int X;
        public readonly int Y;
        public readonly int Width;
        public readonly int Height;

        public Rect(int x, int y, int width, int height)
        {
            X = x;
            Y = y;
            Width = width;
            Height = height;
        }

        public override string ToString()
        {
            return string.Format("{0},{1},{2},{3}", X, Y, Width, Height);
        }

        public static Rect[] ParseList(string value, int expectedCount)
        {
            string[] parts = value.Split(';');

            if (parts.Length < expectedCount)
            {
                return null;
            }

            var result = new List<Rect>();

            foreach (string part in parts.Take(expectedCount))
            {
                string[] values = part.Split(',');
                int x;
                int y;
                int width;
                int height;

                if (values.Length != 4 ||
                    !int.TryParse(values[0], out x) ||
                    !int.TryParse(values[1], out y) ||
                    !int.TryParse(values[2], out width) ||
                    !int.TryParse(values[3], out height) ||
                    width <= 0 ||
                    height <= 0)
                {
                    return null;
                }

                result.Add(new Rect(x, y, width, height));
            }

            return result.ToArray();
        }

        public static string FormatList(IEnumerable<Rect> rectangles)
        {
            return string.Join(";", rectangles.Select(rect => rect.ToString()).ToArray());
        }
    }

    private static class IconLoader
    {
        public static Icon Load(AppConfig config)
        {
            string iconPath = config.GetEffectiveIconPath();

            try
            {
                if (!string.IsNullOrWhiteSpace(iconPath) && File.Exists(iconPath))
                {
                    return new Icon(iconPath);
                }
            }
            catch
            {
            }

            try
            {
                return Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            }
            catch
            {
                return SystemIcons.Application;
            }
        }
    }

    private static class DpiHelper
    {
        public static void EnableDpiAwareness()
        {
            try
            {
                if (Environment.OSVersion.Version.Major >= 6)
                {
                    NativeMethods.SetProcessDpiAwareness(1);
                    return;
                }
            }
            catch
            {
            }

            try
            {
                NativeMethods.SetProcessDPIAware();
            }
            catch
            {
            }
        }
    }

    private static class NativeMethods
    {
        [DllImport("user32.dll")]
        public static extern bool MoveWindow(IntPtr hWnd, int x, int y, int width, int height, bool repaint);

        [DllImport("user32.dll")]
        public static extern bool ShowWindow(IntPtr hWnd, int command);

        [DllImport("user32.dll")]
        public static extern bool IsWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern bool IsWindowVisible(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

        [DllImport("user32.dll")]
        public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out int processId);

        [DllImport("user32.dll")]
        public static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);

        [DllImport("user32.dll")]
        public static extern bool RegisterHotKey(IntPtr hWnd, int id, int fsModifiers, int vk);

        [DllImport("user32.dll")]
        public static extern bool UnregisterHotKey(IntPtr hWnd, int id);

        [DllImport("user32.dll")]
        public static extern bool SetProcessDPIAware();

        [DllImport("shcore.dll")]
        public static extern int SetProcessDpiAwareness(int value);

        public delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

        [StructLayout(LayoutKind.Sequential)]
        public struct RECT
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }
    }
}
