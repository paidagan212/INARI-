using System.ComponentModel;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace InariHomeMenu;

internal sealed class MainForm : Form
{
    readonly NotifyIcon _tray;
    readonly System.Windows.Forms.Timer _animTimer;
    readonly System.Windows.Forms.Timer _hotkeyPoll;
    readonly Panel _panel;
    readonly Label _status;

    CheckBox _aimEnabled = null!;
    NumericUpDown _aimRange = null!;
    ComboBox _aimPrefer = null!;

    TrackBar _brightness = null!;
    TrackBar _masterVol = null!;
    TrackBar _musicVol = null!;
    TrackBar _ambienceVol = null!;
    TrackBar _sfxVol = null!;
    CheckBox _vSync = null!;
    ComboBox _frameLimit = null!;
    TrackBar _camShake = null!;
    TrackBar _padVibe = null!;
    TrackBar _padDead = null!;
    TrackBar _padAssist = null!;
    TrackBar _padSnap = null!;
    CheckBox _showDeath = null!;
    CheckBox _mouseDir = null!;

    NumericUpDown _playerMoveSpeed = null!;
    NumericUpDown _playerMaxHealth = null!;
    NumericUpDown _playerAttackDamage = null!;
    NumericUpDown _kunaiCooldown = null!;
    NumericUpDown _explosiveCooldown = null!;
    NumericUpDown _enemyAttackRange = null!;
    CheckBox _enemyCanAttack = null!;
    NumericUpDown _enemyMaxHealth = null!;

    string _aimPath = "";
    string _bridgePath = "";
    string _attrPath = "";
    string _chineseDir = "";

    readonly System.Windows.Forms.Timer _fxTimer;
    readonly System.Windows.Forms.Timer _gameWatch;
    bool _sawGame;
    DateTime _watchStartedUtc = DateTime.UtcNow;
    float _borderAngle;
    float _glowPhase;
    Panel _glowPanel = null!;

    bool _menuOpen;
    bool _animating;
    int _targetX;
    int _hiddenX;
    int _shownX;
    int _panelW;
    int _panelH;

    IntPtr _hook = IntPtr.Zero;
    Native.LowLevelKeyboardProc? _hookProc;
    bool _homeDown;
    bool _altF12Down;
    bool _altDown;
    bool _altF12PollDown;
    DateTime _lastToggleUtc = DateTime.MinValue;

    public MainForm()
    {
        Text = "INARI 控制菜单";
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.Manual;
        BackColor = Color.FromArgb(18, 18, 24);
        DoubleBuffered = true;
        Opacity = 0.96;
        KeyPreview = true;

        ComputeLayout();
        Bounds = new Rectangle(_hiddenX, 0, _panelW, _panelH);
        _menuOpen = false;

        _panel = new Panel
        {
            Dock = DockStyle.Fill,
            AutoScroll = true,
            BackColor = Color.FromArgb(18, 18, 24),
            Padding = new Padding(24, 20, 24, 20),
        };
        Controls.Add(_panel);
        BuildUi();

        _status = new Label
        {
            AutoSize = false,
            Height = 72,
            Dock = DockStyle.Bottom,
            ForeColor = Color.FromArgb(200, 200, 210),
            Font = new Font("Microsoft YaHei UI", 9f),
            Padding = new Padding(24, 8, 24, 8),
            BackColor = Color.FromArgb(12, 12, 16),
        };
        Controls.Add(_status);

        _animTimer = new System.Windows.Forms.Timer { Interval = 15 };
        _animTimer.Tick += AnimTick;

        _fxTimer = new System.Windows.Forms.Timer { Interval = 33 };
        _fxTimer.Tick += FxTick;
        _fxTimer.Start();

        // Poll physical Alt+F3 in case the registered hotkey is taken.
        // Poll the physical key state as a fallback.
        _hotkeyPoll = new System.Windows.Forms.Timer { Interval = 30 };
        _hotkeyPoll.Tick += PollAltF12;
        _hotkeyPoll.Start();

        _gameWatch = new System.Windows.Forms.Timer { Interval = 500 };
        _gameWatch.Tick += WatchGame;
        _gameWatch.Start();

        _tray = new NotifyIcon
        {
            Visible = true,
            Text = "INARI 控制菜单 (Home / Alt+F3)",
            Icon = SystemIcons.Application,
            ContextMenuStrip = BuildTrayMenu(),
        };
        _tray.DoubleClick += (_, _) => ToggleMenu();

        Load += OnFormLoad;
        FormClosing += OnFormClosing;
        Shown += (_, _) =>
        {
            if (!_menuOpen) HideOverlayImmediate();
        };
    }

    void ComputeLayout()
    {
        var screen = Screen.PrimaryScreen?.Bounds ?? new Rectangle(0, 0, 1920, 1080);
        _panelW = Math.Max(420, screen.Width / 3);
        _panelH = screen.Height;
        _shownX = screen.Left;
        _hiddenX = screen.Left - _panelW;
        _targetX = _hiddenX;
        Location = new Point(_hiddenX, screen.Top);
        Size = new Size(_panelW, _panelH);
    }

    ContextMenuStrip BuildTrayMenu()
    {
        var menu = new ContextMenuStrip();
        menu.Items.Add("打开/关闭菜单 (Home / Alt+F3)", null, (_, _) => ToggleMenu());
        menu.Items.Add("重新加载配置", null, (_, _) => { ReloadFromDisk(); SetStatus("已从磁盘重新加载"); });
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("退出", null, (_, _) => { _tray.Visible = false; Application.Exit(); });
        return menu;
    }

    void BuildUi()
    {
        var y = 8;
        void AddTitle(string text, int size = 16)
        {
            var lb = new Label
            {
                Text = text,
                AutoSize = true,
                ForeColor = Color.White,
                Font = new Font("Microsoft YaHei UI", size, FontStyle.Bold),
                Location = new Point(8, y),
            };
            _panel.Controls.Add(lb);
            y += lb.PreferredHeight + 12;
        }
        void AddHint(string text)
        {
            var lb = new Label
            {
                Text = text,
                AutoSize = false,
                Width = _panelW - 80,
                Height = 40,
                ForeColor = Color.FromArgb(160, 160, 175),
                Font = new Font("Microsoft YaHei UI", 8.5f),
                Location = new Point(8, y),
            };
            _panel.Controls.Add(lb);
            y += 44;
        }
        Label AddLabel(string text)
        {
            var lb = new Label
            {
                Text = text,
                AutoSize = true,
                ForeColor = Color.FromArgb(220, 220, 230),
                Font = new Font("Microsoft YaHei UI", 9.5f),
                Location = new Point(8, y + 4),
            };
            _panel.Controls.Add(lb);
            return lb;
        }

        AddTitle("INARI 控制菜单");
        AddHint("按 Home 或 Alt+F3 开关。面板约占主显示器左三分之一宽。\n左键近战吸附可改；右键苦无叶瞄准不受影响。");

        AddTitle("自动吸附", 13);
        _aimEnabled = new CheckBox
        {
            Text = "启用自动吸附（仅左键近战）",
            AutoSize = true,
            ForeColor = Color.White,
            Font = new Font("Microsoft YaHei UI", 10f),
            Location = new Point(8, y),
            Checked = true,
        };
        _panel.Controls.Add(_aimEnabled);
        y += 36;

        AddLabel("吸附范围（世界单位）");
        _aimRange = new NumericUpDown
        {
            Minimum = 1,
            Maximum = 100,
            DecimalPlaces = 1,
            Increment = 0.5M,
            Value = 14,
            Width = 120,
            Location = new Point(200, y),
            Font = new Font("Microsoft YaHei UI", 10f),
        };
        _panel.Controls.Add(_aimRange);
        y += 40;

        AddLabel("偏好");
        _aimPrefer = new ComboBox
        {
            DropDownStyle = ComboBoxStyle.DropDownList,
            Width = 180,
            Location = new Point(200, y),
            Font = new Font("Microsoft YaHei UI", 10f),
        };
        _aimPrefer.Items.AddRange(new object[] { "最近 (nearest)", "面向 (facing)" });
        _aimPrefer.SelectedIndex = 0;
        _panel.Controls.Add(_aimPrefer);
        y += 44;

        var saveAim = MakeButton("保存吸附设置", 8, y);
        saveAim.Click += (_, _) => SaveAimClicked();
        _panel.Controls.Add(saveAim);
        y += 52;

        AddHint("当前已安装插件：改吸附配置后需重新启动游戏才生效。\n若以后装上 plugin_update，则可热重载（本程序不会替你安装）。");

        AddTitle("游戏设置（桥接）", 13);
        AddHint("写入 home_menu_bridge.cfg，供「准备好的插件更新」在游戏内应用。\n不会直接改 AppData 里的加密存档。未装更新插件时，这些项不会进游戏。");

        _brightness = AddTrack(ref y, "亮度", 0, 100, 50);
        _masterVol = AddTrack(ref y, "主音量", 0, 100, 70);
        _musicVol = AddTrack(ref y, "音乐", 0, 100, 70);
        _ambienceVol = AddTrack(ref y, "环境音", 0, 100, 70);
        _sfxVol = AddTrack(ref y, "音效", 0, 100, 70);

        _vSync = new CheckBox
        {
            Text = "垂直同步",
            AutoSize = true,
            ForeColor = Color.White,
            Font = new Font("Microsoft YaHei UI", 10f),
            Location = new Point(8, y),
            Checked = true,
        };
        _panel.Controls.Add(_vSync);
        y += 36;

        AddLabel("帧率上限");
        _frameLimit = new ComboBox
        {
            DropDownStyle = ComboBoxStyle.DropDownList,
            Width = 160,
            Location = new Point(200, y),
            Font = new Font("Microsoft YaHei UI", 10f),
        };
        _frameLimit.Items.AddRange(new object[] { "None", "Limit30", "Limit60", "Limit120" });
        _frameLimit.SelectedIndex = 0;
        _panel.Controls.Add(_frameLimit);
        y += 40;

        _camShake = AddTrack(ref y, "镜头震动", 0, 100, 100);
        _padVibe = AddTrack(ref y, "手柄震动", 0, 100, 100);
        _padDead = AddTrack(ref y, "手柄死区", 0, 100, 50);
        _padAssist = AddTrack(ref y, "手柄辅助瞄准", 0, 100, 50);
        _padSnap = AddTrack(ref y, "手柄吸附强度", 0, 100, 50);

        _showDeath = new CheckBox
        {
            Text = "显示死亡次数",
            AutoSize = true,
            ForeColor = Color.White,
            Font = new Font("Microsoft YaHei UI", 10f),
            Location = new Point(8, y),
            Checked = true,
        };
        _panel.Controls.Add(_showDeath);
        y += 32;

        _mouseDir = new CheckBox
        {
            Text = "鼠标方向攻击 (mouseDirAttack)",
            AutoSize = true,
            ForeColor = Color.White,
            Font = new Font("Microsoft YaHei UI", 10f),
            Location = new Point(8, y),
            Checked = true,
        };
        _panel.Controls.Add(_mouseDir);
        y += 44;

        var saveBridge = MakeButton("保存游戏设置桥接（并请求应用）", 8, y);
        saveBridge.Width = 320;
        saveBridge.Click += (_, _) => SaveBridgeClicked();
        _panel.Controls.Add(saveBridge);
        y += 52;

        AddTitle("玩家属性", 13);
        AddHint("改完点「保存属性修改」。插件写入 StatType / CombatProfile 等真实字段。" + "\n" + "需已装 AttributeBridge 插件，且进关卡后才有玩家实体。");
        _playerMoveSpeed = AddNumeric(ref y, "移速 (MoveSpeed)", 0.5m, 30m, 6m, 0.5m);
        _playerMaxHealth = AddNumeric(ref y, "最大生命 (MaxHealth)", 1m, 999m, 1m, 1m);
        _playerAttackDamage = AddNumeric(ref y, "攻击伤害 (AttackDamage)", 0m, 999m, 1m, 1m);
        _kunaiCooldown = AddNumeric(ref y, "苦无冷却 (秒)", 0m, 30m, 0.5m, 0.1m);
        _explosiveCooldown = AddNumeric(ref y, "爆炸苦无冷却 (秒)", 0m, 60m, 2m, 0.1m);

        AddTitle("敌人属性", 13);
        AddHint("攻击距离写入 EnemyProfile.AttackRange；生命写入 MaxHealth。" + "\n" + "关闭「敌人会攻击」会拦截 CanPromoteToAttack。");
        _enemyAttackRange = AddNumeric(ref y, "敌人攻击距离", 0m, 50m, 4m, 0.5m);
        _enemyMaxHealth = AddNumeric(ref y, "敌人最大生命", 1m, 9999m, 50m, 1m);
        _enemyCanAttack = new CheckBox
        {
            Text = "敌人会攻击",
            AutoSize = true,
            ForeColor = Color.White,
            Font = new Font("Microsoft YaHei UI", 10f),
            Location = new Point(8, y),
            Checked = true,
        };
        _panel.Controls.Add(_enemyCanAttack);
        y += 40;

        var saveAttr = MakeButton("保存属性修改（并请求应用）", 8, y);
        saveAttr.Width = 320;
        saveAttr.Click += (_, _) => SaveAttributesClicked();
        _panel.Controls.Add(saveAttr);
        y += 52;

        var reload = MakeButton("从磁盘刷新", 8, y);
        reload.Click += (_, _) => { ReloadFromDisk(); SetStatus("已刷新"); };
        _panel.Controls.Add(reload);

        var closeBtn = MakeButton("关闭菜单", 180, y);
        closeBtn.Click += (_, _) => CloseMenu();
        _panel.Controls.Add(closeBtn);
        y += 60;

        AddHint("建议后续可加的选项（已对应 GameSettingData）：\n语言 languageCode、画面模式 screenMode、分辨率索引、\nCameraShakeSetting（Full/Reduced/Off）等。");
    }

    TrackBar AddTrack(ref int y, string title, int min, int max, int value)
    {
        var lb = new Label
        {
            Text = title,
            AutoSize = true,
            ForeColor = Color.FromArgb(220, 220, 230),
            Font = new Font("Microsoft YaHei UI", 9.5f),
            Location = new Point(8, y + 6),
        };
        _panel.Controls.Add(lb);
        var valLb = new Label
        {
            Text = value.ToString(),
            AutoSize = true,
            ForeColor = Color.FromArgb(180, 180, 200),
            Font = new Font("Microsoft YaHei UI", 9f),
            Location = new Point(_panelW - 100, y + 6),
            Tag = "val",
        };
        _panel.Controls.Add(valLb);
        var tb = new TrackBar
        {
            Minimum = min,
            Maximum = max,
            Value = Math.Clamp(value, min, max),
            TickStyle = TickStyle.None,
            Width = Math.Min(360, _panelW - 160),
            Location = new Point(140, y),
        };
        tb.ValueChanged += (_, _) => { valLb.Text = tb.Value.ToString(); };
        _panel.Controls.Add(tb);
        y += 44;
        return tb;
    }


    NumericUpDown AddNumeric(ref int y, string title, decimal min, decimal max, decimal value, decimal step)
    {
        var lb = new Label
        {
            Text = title,
            AutoSize = true,
            ForeColor = Color.FromArgb(220, 220, 230),
            Font = new Font("Microsoft YaHei UI", 9.5f),
            Location = new Point(8, y + 4),
        };
        _panel.Controls.Add(lb);
        var nud = new NumericUpDown
        {
            Minimum = min,
            Maximum = max,
            DecimalPlaces = step < 1 ? 2 : 1,
            Increment = step,
            Value = Math.Clamp(value, min, max),
            Width = 120,
            Location = new Point(Math.Max(200, _panelW - 200), y),
            Font = new Font("Microsoft YaHei UI", 10f),
        };
        _panel.Controls.Add(nud);
        y += 40;
        return nud;
    }

    static Button MakeButton(string text, int x, int y)
    {
        return new Button
        {
            Text = text,
            Location = new Point(x, y),
            Width = 160,
            Height = 36,
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(70, 90, 160),
            ForeColor = Color.White,
            Font = new Font("Microsoft YaHei UI", 9.5f),
            Cursor = Cursors.Hand,
        };
    }

    void OnFormLoad(object? sender, EventArgs e)
    {
        // Hide from alt-tab a bit
        var style = Native.GetWindowLong(Handle, Native.GWL_EXSTYLE);
        Native.SetWindowLong(Handle, Native.GWL_EXSTYLE, (style | Native.WS_EX_TOOLWINDOW) & ~Native.WS_EX_APPWINDOW);

        var ok = Native.RegisterHotKey(Handle, Native.HOTKEY_ID, Native.MOD_NOREPEAT, Native.VK_HOME);
        var okAlt = Native.RegisterHotKey(Handle, Native.HOTKEY_ID_ALT_F12, Native.MOD_ALT | Native.MOD_NOREPEAT, Native.VK_F3);
        LogHotkey("register home=" + ok + " altf3=" + okAlt);
        InstallKeyboardHook();
        ReloadFromDisk();
        SetStatus((ok ? "已注册 Home。" : "Home 热键注册失败，改用键盘钩子。")
            + (okAlt ? " 已注册 Alt+F3。" : " Alt+F3 热键注册失败，改用键盘钩子。"));
        HideOverlayImmediate();
    }

    void OnFormClosing(object? sender, FormClosingEventArgs e)
    {
        try { Native.UnregisterHotKey(Handle, Native.HOTKEY_ID); } catch { }
        try { Native.UnregisterHotKey(Handle, Native.HOTKEY_ID_ALT_F12); } catch { }
        if (_hook != IntPtr.Zero)
        {
            Native.UnhookWindowsHookEx(_hook);
            _hook = IntPtr.Zero;
        }
        _tray.Visible = false;
        _tray.Dispose();
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == Native.WM_HOTKEY)
        {
            int id = m.WParam.ToInt32();
            if (id == Native.HOTKEY_ID || id == Native.HOTKEY_ID_ALT_F12)
            {
                LogHotkey("wm_hotkey id=" + id);
                ToggleMenu();
            }
        }
        base.WndProc(ref m);
    }

    void InstallKeyboardHook()
    {
        _hookProc = HookCallback;
        using var cur = System.Diagnostics.Process.GetCurrentProcess();
        using var mod = cur.MainModule;
        var hMod = Native.GetModuleHandle(mod?.ModuleName);
        _hook = Native.SetWindowsHookEx(Native.WH_KEYBOARD_LL, _hookProc, hMod, 0);
        LogHotkey("hook=" + (_hook != IntPtr.Zero ? "ok" : "fail"));
    }

    void PollAltF12(object? sender, EventArgs e)
    {
        bool f12 = (Native.GetAsyncKeyState(Native.VK_F3) & 0x8000) != 0;
        bool alt = _altDown
            || (Native.GetAsyncKeyState(Native.VK_MENU) & 0x8000) != 0
            || (Native.GetAsyncKeyState(Native.VK_LMENU) & 0x8000) != 0
            || (Native.GetAsyncKeyState(Native.VK_RMENU) & 0x8000) != 0;
        bool combo = alt && f12;
        if (combo && !_altF12PollDown)
        {
            _altF12PollDown = true;
            LogHotkey("poll Alt+F3");
            ToggleMenu();
        }
        else if (!combo)
        {
            _altF12PollDown = false;
        }
    }

    static void LogHotkey(string line)
    {
        try
        {
            var path = Path.Combine(AppContext.BaseDirectory, "hotkey.log");
            File.AppendAllText(path, DateTime.Now.ToString("HH:mm:ss.fff") + " " + line + Environment.NewLine);
        }
        catch { }
    }

    static bool IsAltKey(uint vk)
    {
        return vk == Native.VK_MENU || vk == Native.VK_LMENU || vk == Native.VK_RMENU;
    }

    bool AltHeld(uint flags)
    {
        if (_altDown) return true;
        if ((flags & 0x20) != 0) return true; // LLKHF_ALTDOWN
        return (Native.GetAsyncKeyState(Native.VK_MENU) & 0x8000) != 0
            || (Native.GetAsyncKeyState(Native.VK_LMENU) & 0x8000) != 0
            || (Native.GetAsyncKeyState(Native.VK_RMENU) & 0x8000) != 0;
    }

    IntPtr HookCallback(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0 && (wParam == (IntPtr)Native.WM_KEYDOWN || wParam == (IntPtr)Native.WM_SYSKEYDOWN))
        {
            var info = Marshal.PtrToStructure<Native.KBDLLHOOKSTRUCT>(lParam);
            if (IsAltKey(info.vkCode)) _altDown = true;
            if (info.vkCode == Native.VK_HOME)
            {
                if (!_homeDown)
                {
                    _homeDown = true;
                    BeginInvoke(new Action(ToggleMenu));
                }
            }
            else if (info.vkCode == Native.VK_F3)
            {
                LogHotkey("hook F12 alt=" + AltHeld(info.flags) + " flags=" + info.flags);
            }
            if (info.vkCode == Native.VK_F3 && AltHeld(info.flags))
            {
                if (!_altF12Down)
                {
                    _altF12Down = true;
                    BeginInvoke(new Action(ToggleMenu));
                }
            }
        }
        if (nCode >= 0 && (wParam == (IntPtr)0x0101 || wParam == (IntPtr)Native.WM_SYSKEYUP))
        {
            var info = Marshal.PtrToStructure<Native.KBDLLHOOKSTRUCT>(lParam);
            if (info.vkCode == Native.VK_HOME) _homeDown = false;
            if (info.vkCode == Native.VK_F3) _altF12Down = false;
            if (IsAltKey(info.vkCode)) _altDown = false;
        }
        return Native.CallNextHookEx(_hook, nCode, wParam, lParam);
    }

    public void ToggleMenu()
    {
        // RegisterHotKey + LL hook can both see Home; debounce
        var now = DateTime.UtcNow;
        if ((now - _lastToggleUtc).TotalMilliseconds < 350) return;
        _lastToggleUtc = now;
        if (_menuOpen) CloseMenu();
        else OpenMenu();
    }

    void OpenMenu()
    {
        ComputeLayout();
        ReloadFromDisk();
        _menuOpen = true;
        Show();
        _targetX = _shownX;
        _animating = true;
        _animTimer.Start();
        Native.SetForegroundWindow(Handle);
    }

    void CloseMenu()
    {
        _menuOpen = false;
        _targetX = _hiddenX;
        _animating = true;
        _animTimer.Start();
    }

    void HideOverlayImmediate()
    {
        _menuOpen = false;
        _animating = false;
        _animTimer.Stop();
        Location = new Point(_hiddenX, Screen.PrimaryScreen?.Bounds.Top ?? 0);
        // keep form alive for hotkeys; do not Hide() so WndProc still works
        // Actually Hide() breaks RegisterHotKey on some systems — keep shown off-screen
        Show();
        Location = new Point(_hiddenX, Screen.PrimaryScreen?.Bounds.Top ?? 0);
    }

    void AnimTick(object? sender, EventArgs e)
    {
        var x = Location.X;
        var dx = _targetX - x;
        var step = Math.Max(8, Math.Abs(dx) / 4);
        // The minimum step is 8px, and the old stop window was only 2px.
        // Near the target that step jumped past the window and reversed forever,
        // which made the open panel shake left and right.
        if (Math.Abs(dx) <= 2 || Math.Abs(dx) <= step)
        {
            Location = new Point(_targetX, Location.Y);
            _animating = false;
            _animTimer.Stop();
            return;
        }
        Location = new Point(x + Math.Sign(dx) * step, Location.Y);
    }

    void WatchGame(object? sender, EventArgs e)
    {
        bool running = false;
        try
        {
            var procs = System.Diagnostics.Process.GetProcessesByName("Inari");
            running = procs.Length > 0;
            foreach (var proc in procs) proc.Dispose();
        }
        catch
        {
            return;
        }
        if (running)
        {
            _sawGame = true;
            return;
        }
        // Started together with the game. If the game is already gone, or never
        // showed up shortly after launch, close this panel so it cannot stay on the desktop.
        if (_sawGame || (DateTime.UtcNow - _watchStartedUtc).TotalSeconds >= 8)
        {
            LogHotkey("game exited, closing menu");
            _gameWatch.Stop();
            Close();
        }
    }

    void ReloadFromDisk()
    {
        (_chineseDir, _aimPath, _bridgePath, _attrPath) = ConfigIO.ResolvePaths();
        var aim = ConfigIO.LoadAim(_aimPath);
        _aimEnabled.Checked = aim.Enabled;
        _aimRange.Value = (decimal)Math.Clamp(aim.Range, (float)_aimRange.Minimum, (float)_aimRange.Maximum);
        _aimPrefer.SelectedIndex = aim.Prefer == "facing" ? 1 : 0;

        var br = ConfigIO.LoadBridge(_bridgePath);
        if (br.Brightness.HasValue) _brightness.Value = (int)Math.Clamp(br.Brightness.Value * 100f, 0, 100);
        if (br.MasterVolume.HasValue) _masterVol.Value = (int)Math.Clamp(br.MasterVolume.Value * 100f, 0, 100);
        if (br.MusicVolume.HasValue) _musicVol.Value = (int)Math.Clamp(br.MusicVolume.Value * 100f, 0, 100);
        if (br.AmbienceVolume.HasValue) _ambienceVol.Value = (int)Math.Clamp(br.AmbienceVolume.Value * 100f, 0, 100);
        if (br.SfxVolume.HasValue) _sfxVol.Value = (int)Math.Clamp(br.SfxVolume.Value * 100f, 0, 100);
        if (br.VSyncOn.HasValue) _vSync.Checked = br.VSyncOn.Value;
        if (!string.IsNullOrEmpty(br.FrameLimit))
        {
            var idx = _frameLimit.Items.IndexOf(br.FrameLimit);
            if (idx >= 0) _frameLimit.SelectedIndex = idx;
        }
        if (br.CameraShakeLevel.HasValue) _camShake.Value = (int)Math.Clamp(br.CameraShakeLevel.Value * 50f, 0, 100); // game default ~2
        if (br.GamepadVibeAmount.HasValue) _padVibe.Value = (int)Math.Clamp(br.GamepadVibeAmount.Value * 100f, 0, 100);
        if (br.GamePadDeadZoneSensitivity.HasValue) _padDead.Value = (int)Math.Clamp(br.GamePadDeadZoneSensitivity.Value * 100f, 0, 100);
        if (br.GamePadAimAssistStrength.HasValue) _padAssist.Value = (int)Math.Clamp(br.GamePadAimAssistStrength.Value * 100f, 0, 100);
        if (br.GamePadAimSnapStrength.HasValue) _padSnap.Value = (int)Math.Clamp(br.GamePadAimSnapStrength.Value * 100f, 0, 100);
        if (br.ShowDeathCount.HasValue) _showDeath.Checked = br.ShowDeathCount.Value;
        if (br.MouseDirAttack.HasValue) _mouseDir.Checked = br.MouseDirAttack.Value;

        var attr = ConfigIO.LoadAttributes(_attrPath);
        _playerMoveSpeed.Value = ClampDec(attr.PlayerMoveSpeed, _playerMoveSpeed);
        _playerMaxHealth.Value = ClampDec(attr.PlayerMaxHealth, _playerMaxHealth);
        _playerAttackDamage.Value = ClampDec(attr.PlayerAttackDamage, _playerAttackDamage);
        _kunaiCooldown.Value = ClampDec(attr.PlayerKunaiCooldown, _kunaiCooldown);
        _explosiveCooldown.Value = ClampDec(attr.PlayerExplosiveCooldown, _explosiveCooldown);
        _enemyAttackRange.Value = ClampDec(attr.EnemyAttackRange, _enemyAttackRange);
        _enemyCanAttack.Checked = attr.EnemyCanAttack;
        if (attr.EnemyMaxHealth.HasValue)
            _enemyMaxHealth.Value = ClampDec(attr.EnemyMaxHealth.Value, _enemyMaxHealth);

        SetStatus($"配置目录: {_chineseDir}\n吸附: {_aimPath}\n存在: {File.Exists(_aimPath)}");
    }

    void SaveAimClicked()
    {
        try
        {
            var cfg = new AimAssistConfig
            {
                Enabled = _aimEnabled.Checked,
                Range = (float)_aimRange.Value,
                Prefer = _aimPrefer.SelectedIndex == 1 ? "facing" : "nearest",
            };
            ConfigIO.SaveAim(_aimPath, cfg);
            // also write a local mirror for verification without needing game folder write rights issues
            var mirror = Path.Combine(ConfigIO.AppDir, "aim_assist.last_saved.cfg");
            ConfigIO.SaveAim(mirror, cfg);
            SetStatus($"已写入吸附配置 range={cfg.Range}。\n当前已安装插件：下次启动游戏后生效。\n镜像: {mirror}");
        }
        catch (Exception ex)
        {
            SetStatus("保存吸附失败: " + ex.Message + "\n若无管理员权限写 Program Files，请改 paths.ini 或用管理员运行。");
        }
    }

    void SaveBridgeClicked()
    {
        try
        {
            var cfg = new BridgeConfig
            {
                Brightness = _brightness.Value / 100f,
                MasterVolume = _masterVol.Value / 100f,
                MusicVolume = _musicVol.Value / 100f,
                AmbienceVolume = _ambienceVol.Value / 100f,
                SfxVolume = _sfxVol.Value / 100f,
                VSyncOn = _vSync.Checked,
                FrameLimit = _frameLimit.SelectedItem?.ToString() ?? "None",
                CameraShakeLevel = _camShake.Value / 50f,
                GamepadVibeAmount = _padVibe.Value / 100f,
                GamePadDeadZoneSensitivity = _padDead.Value / 100f,
                GamePadAimAssistStrength = _padAssist.Value / 100f,
                GamePadAimSnapStrength = _padSnap.Value / 100f,
                ShowDeathCount = _showDeath.Checked,
                MouseDirAttack = _mouseDir.Checked,
                ApplyRequested = true,
            };
            ConfigIO.SaveBridge(_bridgePath, cfg);
            var mirror = Path.Combine(ConfigIO.AppDir, "home_menu_bridge.last_saved.cfg");
            ConfigIO.SaveBridge(mirror, cfg);
            SetStatus("已写入游戏设置桥接（apply=true）。\n未安装 plugin_update 时游戏内不会应用。\n本程序未改加密存档。");
        }
        catch (Exception ex)
        {
            SetStatus("保存桥接失败: " + ex.Message);
        }
    }

    static decimal ClampDec(float v, NumericUpDown nud) =>
        Math.Clamp((decimal)v, nud.Minimum, nud.Maximum);

    void SaveAttributesClicked()
    {
        try
        {
            var cfg = new AttributeConfig
            {
                PlayerMoveSpeed = (float)_playerMoveSpeed.Value,
                PlayerMaxHealth = (float)_playerMaxHealth.Value,
                PlayerAttackDamage = (float)_playerAttackDamage.Value,
                PlayerKunaiCooldown = (float)_kunaiCooldown.Value,
                PlayerExplosiveCooldown = (float)_explosiveCooldown.Value,
                EnemyAttackRange = (float)_enemyAttackRange.Value,
                EnemyCanAttack = _enemyCanAttack.Checked,
                EnemyMaxHealth = (float)_enemyMaxHealth.Value,
                ApplyRequested = true,
            };
            ConfigIO.SaveAttributes(_attrPath, cfg);
            var mirror = Path.Combine(ConfigIO.AppDir, "attribute_bridge.last_saved.cfg");
            ConfigIO.SaveAttributes(mirror, cfg);
            SetStatus("已写入属性桥接（apply=true）。" + Environment.NewLine + "进关卡后插件会应用到玩家/敌人。" + Environment.NewLine + "镜像: " + mirror);
        }
        catch (Exception ex)
        {
            SetStatus("保存属性失败: " + ex.Message);
        }
    }

    void FxTick(object? sender, EventArgs e)
    {
        _borderAngle = (_borderAngle + 3f) % 360f;
        _glowPhase += 0.08f;
        if (_glowPanel != null && !_glowPanel.IsDisposed)
        {
            float breath = (float)((Math.Sin(_glowPhase) + 1.0) * 0.5);
            int a = 40 + (int)(70 * breath);
            _glowPanel.BackColor = Color.FromArgb(a, 60, 100, 220);
        }
        Invalidate();
    }

    void EnsureGlowPanel()
    {
        if (_glowPanel != null) return;
        _glowPanel = new Panel
        {
            Height = 72,
            Dock = DockStyle.None,
            Width = Width,
            Left = 0,
            Top = Math.Max(0, Height - 72 - _status.Height),
            BackColor = Color.FromArgb(50, 60, 100, 220),
        };
        Controls.Add(_glowPanel);
        _glowPanel.SendToBack();
        _panel.BringToFront();
        _status.BringToFront();
    }

    void SetStatus(string text) => _status.Text = text;

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        EnsureGlowPanel();
        if (_glowPanel != null && !_glowPanel.IsDisposed)
        {
            _glowPanel.Width = Width;
            _glowPanel.Top = Math.Max(0, Height - _glowPanel.Height - _status.Height);
        }
        using var brush = new LinearGradientBrush(ClientRectangle,
            Color.FromArgb(22, 24, 36), Color.FromArgb(12, 12, 18), 90f);
        e.Graphics.FillRectangle(brush, ClientRectangle);

        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var path = new GraphicsPath())
        {
            var rect = new Rectangle(1, 1, Math.Max(1, Width - 3), Math.Max(1, Height - 3));
            path.AddRectangle(rect);
            using var lb = new LinearGradientBrush(rect,
                Color.FromArgb(255, 80, 160, 255),
                Color.FromArgb(255, 200, 80, 220),
                _borderAngle);
            using var pen = new Pen(lb, 3f);
            g.DrawPath(pen, path);
        }
        using var edge = new Pen(Color.FromArgb(120, 140, 220), 2);
        e.Graphics.DrawLine(edge, Width - 1, 0, Width - 1, Height);
    }
}
