using System;
using System.IO;
using System.IO.Compression;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using System.Diagnostics;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace ClearSkyCoop.Launcher
{
    public class MainForm : Form
    {
        private LobbyBeaconService _beaconService;
        private string _gamePath;
        private string _localIp = "127.0.0.1";

        // Custom Titlebar
        private TitleBarControl _titleBar;

        // Navigation Sidebar
        private Panel _sidebar;
        private ModernButton _btnNavLobby;
        private ModernButton _btnNavHost;
        private ModernButton _btnNavSettings;
        private ModernButton _btnNavDiag;
        private Label _lblSidebarPlayer;
        private Label _lblSidebarIp;
        private Label _lblSidebarAdapter;

        // Content Area & Pages
        private Panel _contentPanel;
        private Panel _topBar;
        private Label _lblPageTitle;
        private StatusPillBadge _lblNetworkBadge;
        private StatusPillBadge _lblModBadge;

        private Panel _pageLobby;
        private Panel _pageHost;
        private Panel _pageSettings;
        private Panel _pageDiag;
        private Panel[] _pages;
        private ModernButton[] _navButtons;

        // Page 1: Lobby Controls
        private ModernCard _serverCard;
        private Panel _lobbySetupBanner;
        private Label _lblLobbySetupText;
        private ListView _lvServers;
        private ModernTextBox _tbPlayerName;
        private ModernTextBox _tbDirectIp;
        private ModernTextBox _tbDirectPort;
        private ModernButton _btnJoinSelected;
        private StatusPillBadge _joinLamp;
        private ModernButton _btnDirectConnect;
        private ModernButton _btnRefreshLobby;
        private ModernButton _btnQuickRecent;
        private ModernButton _btnCheckNat;
        private Label _lblLobbyEmpty;
        private Label _lblDirectFeedback;
        private ModernButton _btnSidebarCopyIp;
        private ToolTip _toolTip;
        private string _cachedAdapterLabel = "127.0.0.1";
        private bool _configDirty;
        private Timer _modStatusTimer;
        private readonly List<Timer> _ephemeralTimers = new List<Timer>();

        // Page 2: Host Controls
        private ModernTextBox _tbHostServerName;
        private ModernTextBox _tbHostPlayerName;
        private TacticalPortStepper _nudHostPort;
        private TacticalToggle _cbHostBroadcast;
        private TacticalToggle _cbHostSkipIntro;
        private ModernButton _btnStartHost;
        private ModernButton _btnStopHostBeacon;
        private ModernButton _btnCopyHostIp;
        private ModernButton _btnDiscoverHostNat;
        private Label _lblHostLiveStatus;
        private Label _lblHostAddressCopy;
        private string _lastP2PInviteCode;
        private Process _hostedProcess;
        private Process _clientProcess;
        private Timer _procMonitorTimer;

        // Page 3: Settings Controls
        private ModernTextBox _tbGamePath;
        private ModernButton _btnBrowse;
        private ModernButton _btnDeployMod;
        private Label _lblSettingsModStatus;
        private TacticalToggle _cbGlobalSkipIntro;
        private ModernButton _btnOpenGameFolder;
        private ModernButton _btnOpenLogsFolder;
        private ModernButton _btnFirewall;
        private ModernButton _btnRedetect;

        // Page 4: Diagnostics Controls
        private ModernButton _btnGenerateDiag;
        private ModernButton _btnOpenDiagFolder;
        private Label _lblDiagStatus;
        private Label _lblDiagTelemetry;
        private LauncherConfig _config;
        private Timer _saveDebounceTimer;

        public MainForm()
        {
            this.SetStyle(ControlStyles.AllPaintingInWmPaint |
                           ControlStyles.UserPaint |
                           ControlStyles.OptimizedDoubleBuffer |
                           ControlStyles.ResizeRedraw, true);

            InitializeForm();
            InitializeComponents();
            InitializeLogic();
        }

        private void InitializeForm()
        {
            this.Text = "S.T.A.L.K.E.R. Clear Sky - Tactical PDA Co-op";
            this.FormBorderStyle = FormBorderStyle.None;
            this.Size = Theme.SS(980, 620);
            this.MinimumSize = Theme.SS(920, 560);
            this.StartPosition = FormStartPosition.CenterScreen;
            this.BackColor = Theme.BgRoot;
            this.ForeColor = Theme.Ink;
            this.Font = Theme.FontRegular;
            this.KeyPreview = true;

            try
            {
                string iconPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "app.ico");
                if (File.Exists(iconPath))
                {
                    this.Icon = new Icon(iconPath);
                }
                else
                {
                    string exe = Assembly.GetExecutingAssembly().Location;
                    if (!string.IsNullOrEmpty(exe) && File.Exists(exe))
                        this.Icon = Icon.ExtractAssociatedIcon(exe);
                }
            }
            catch { }

            this.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.F5) RefreshLobbyServers();
            };
        }

        protected override CreateParams CreateParams
        {
            get
            {
                const int WS_MINIMIZEBOX = 0x00020000;
                const int WS_MAXIMIZEBOX = 0x00010000;
                const int WS_SYSMENU = 0x00080000;
                CreateParams cp = base.CreateParams;
                cp.Style |= WS_MINIMIZEBOX | WS_MAXIMIZEBOX | WS_SYSMENU;
                return cp;
            }
        }

        protected override void WndProc(ref Message m)
        {
            const int WM_NCHITTEST = 0x0084;
            const int HTLEFT = 10, HTRIGHT = 11, HTTOP = 12, HTTOPLEFT = 13, HTTOPRIGHT = 14;
            const int HTBOTTOM = 15, HTBOTTOMLEFT = 16, HTBOTTOMRIGHT = 17;
            if (m.Msg == WM_NCHITTEST && WindowState == FormWindowState.Normal)
            {
                base.WndProc(ref m);
                Point pt = PointToClient(new Point((int)m.LParam & 0xFFFF, ((int)m.LParam >> 16) & 0xFFFF));
                int grip = Theme.S(6);
                bool left = pt.X <= grip, right = pt.X >= ClientSize.Width - grip;
                bool top = pt.Y <= grip, bottom = pt.Y >= ClientSize.Height - grip;
                if (left && top) { m.Result = (IntPtr)HTTOPLEFT; return; }
                if (right && top) { m.Result = (IntPtr)HTTOPRIGHT; return; }
                if (left && bottom) { m.Result = (IntPtr)HTBOTTOMLEFT; return; }
                if (right && bottom) { m.Result = (IntPtr)HTBOTTOMRIGHT; return; }
                if (left) { m.Result = (IntPtr)HTLEFT; return; }
                if (right) { m.Result = (IntPtr)HTRIGHT; return; }
                if (top) { m.Result = (IntPtr)HTTOP; return; }
                if (bottom) { m.Result = (IntPtr)HTBOTTOM; return; }
                return;
            }
            base.WndProc(ref m);
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            UpdateMaximizedBounds();
        }

        protected override void OnLocationChanged(EventArgs e)
        {
            base.OnLocationChanged(e);
            UpdateMaximizedBounds();
        }

        private void UpdateMaximizedBounds()
        {
            if (!IsHandleCreated || WindowState == FormWindowState.Maximized) return;
            Screen sc = Screen.FromHandle(this.Handle);
            Rectangle wa = sc.WorkingArea;
            Rectangle sb = sc.Bounds;
            this.MaximizedBounds = new Rectangle(wa.Left - sb.Left, wa.Top - sb.Top, wa.Width, wa.Height);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            using (Pen edge = new Pen(Theme.Line, Theme.SF(1)))
                e.Graphics.DrawRectangle(edge, 0, 0, Width - 1, Height - 1);
        }

        private void InitializeComponents()
        {
            _titleBar = new TitleBarControl(this);

            Panel bodyPanel = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = Theme.BgRoot
            };

            BuildSidebar();

            _contentPanel = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = Theme.BgRoot,
                Padding = Theme.SP(14, 6, 16, 12)
            };

            BuildTopBar();

            Panel pagesContainer = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = Theme.BgRoot
            };

            BuildLobbyPage();
            BuildHostPage();
            BuildSettingsPage();
            BuildDiagnosticsPage();

            _pages = new Panel[] { _pageLobby, _pageHost, _pageSettings, _pageDiag };
            _navButtons = new ModernButton[] { _btnNavLobby, _btnNavHost, _btnNavSettings, _btnNavDiag };

            foreach (Panel p in _pages) pagesContainer.Controls.Add(p);

            _contentPanel.Controls.Add(pagesContainer);
            _contentPanel.Controls.Add(_topBar);
            _topBar.SendToBack();
            pagesContainer.BringToFront();

            bodyPanel.Controls.Add(_contentPanel);
            bodyPanel.Controls.Add(_sidebar);
            _contentPanel.BringToFront();

            this.Controls.Add(bodyPanel);
            this.Controls.Add(_titleBar);
            _titleBar.BringToFront();
            bodyPanel.BringToFront();

            SwitchPage(0);
        }

        private void BuildSidebar()
        {
            int railWidth = Theme.S(196);
            _sidebar = new Panel
            {
                Dock = DockStyle.Left,
                Width = railWidth,
                BackColor = Theme.BgRail
            };
            _sidebar.Paint += (s, e) =>
            {
                using (Pen edge = new Pen(Theme.Line, Theme.SF(1)))
                    e.Graphics.DrawLine(edge, _sidebar.Width - 1, 0, _sidebar.Width - 1, _sidebar.Height);
            };

            _toolTip = new ToolTip();

            Panel bottomProfile = new Panel
            {
                Dock = DockStyle.Bottom,
                Height = Theme.S(108),
                BackColor = Theme.BgHeader
            };
            bottomProfile.Paint += (s, e) =>
            {
                using (Pen rule = new Pen(Theme.Line, Theme.SF(1)))
                    e.Graphics.DrawLine(rule, 0, 0, bottomProfile.Width, 0);
            };

            _lblSidebarPlayer = new Label
            {
                Text = "Player: " + Environment.UserName,
                Font = Theme.FontSmallBold,
                ForeColor = Theme.Ink,
                BackColor = Theme.BgHeader,
                UseMnemonic = false,
                AutoEllipsis = true,
                Location = Theme.PT(12, 8),
                Size = Theme.SS(172, 18)
            };
            _lblSidebarIp = new Label
            {
                Text = "IP: " + _localIp,
                Font = Theme.FontMonoSmall,
                ForeColor = Theme.AccentHazard,
                BackColor = Theme.BgHeader,
                UseMnemonic = false,
                AutoEllipsis = true,
                Location = Theme.PT(12, 28),
                Size = Theme.SS(172, 18)
            };
            _lblSidebarAdapter = new Label
            {
                Text = "Adapter: detecting...",
                Font = Theme.FontMicro,
                ForeColor = Theme.InkDim,
                BackColor = Theme.BgHeader,
                UseMnemonic = false,
                AutoEllipsis = true,
                Location = Theme.PT(12, 47),
                Size = Theme.SS(172, 16)
            };
            _btnSidebarCopyIp = new ModernButton
            {
                Text = "Copy IP",
                Icon = IconType.Copy,
                AccessibleName = "CopySidebarIp",
                Location = Theme.PT(12, 68),
                Size = Theme.SS(172, 28),
                Variant = ButtonVariant.Secondary,
                Font = Theme.FontSmallBold
            };
            _btnSidebarCopyIp.Click += (s, e) =>
            {
                try
                {
                    Clipboard.SetText(_localIp);
                    SetTemporaryControlText(_btnSidebarCopyIp, "Copied", "Copy IP", 1000);
                }
                catch { }
            };
            bottomProfile.Controls.Add(_btnSidebarCopyIp);
            bottomProfile.Controls.Add(_lblSidebarAdapter);
            bottomProfile.Controls.Add(_lblSidebarIp);
            bottomProfile.Controls.Add(_lblSidebarPlayer);

            Panel navContainer = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = Theme.BgRail,
                Padding = Theme.SP(10, 14, 10, 10)
            };

            _btnNavLobby = CreateNavButton("Sessions", IconType.Radar, "NavLobby", 0);
            _btnNavHost = CreateNavButton("Host", IconType.Signal, "NavHost", 1);
            _btnNavSettings = CreateNavButton("Settings", IconType.Gear, "NavSettings", 2);
            _btnNavDiag = CreateNavButton("Diagnostics", IconType.Wrench, "NavDiag", 3);

            int navTop = Theme.S(14);
            int navStep = Theme.S(48);
            _btnNavLobby.Top = navTop;
            _btnNavHost.Top = navTop + navStep;
            _btnNavSettings.Top = navTop + navStep * 2;
            _btnNavDiag.Top = navTop + navStep * 3;

            navContainer.Controls.Add(_btnNavLobby);
            navContainer.Controls.Add(_btnNavHost);
            navContainer.Controls.Add(_btnNavSettings);
            navContainer.Controls.Add(_btnNavDiag);

            _sidebar.Controls.Add(navContainer);
            _sidebar.Controls.Add(bottomProfile);
            bottomProfile.SendToBack();
            navContainer.BringToFront();
        }

        private ModernButton CreateNavButton(string text, IconType icon, string accessibleName, int pageIndex)
        {
            ModernButton btn = new ModernButton
            {
                Text = text,
                Icon = icon,
                AccessibleName = accessibleName,
                Variant = ButtonVariant.Nav,
                Left = Theme.S(10),
                Width = Theme.S(176),
                Height = Theme.S(42),
                Font = Theme.FontSmallBold
            };
            btn.Click += (s, e) => SwitchPage(pageIndex);
            return btn;
        }

        private void BuildTopBar()
        {
            _topBar = new Panel
            {
                Dock = DockStyle.Top,
                Height = Theme.S(42),
                Padding = new Padding(0, 0, 0, 1),
                BackColor = Theme.BgRoot
            };
            _topBar.Paint += (s, e) =>
            {
                using (Pen rule = new Pen(Theme.Line, Theme.SF(1)))
                    e.Graphics.DrawLine(rule, 0, _topBar.Height - 1, _topBar.Width, _topBar.Height - 1);
            };

            _lblPageTitle = new Label
            {
                Text = "Sessions",
                Font = Theme.FontTitle,
                ForeColor = Theme.Ink,
                BackColor = Theme.BgRoot,
                AutoSize = false,
                Size = Theme.SS(380, 36),
                TextAlign = ContentAlignment.MiddleLeft,
                UseMnemonic = false,
                Location = Theme.PT(8, 2)
            };

            FlowLayoutPanel badgePanel = new FlowLayoutPanel
            {
                Dock = DockStyle.Right,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                WrapContents = false,
                BackColor = Theme.BgRoot,
                FlowDirection = FlowDirection.LeftToRight
            };

            _lblNetworkBadge = new StatusPillBadge
            {
                Text = "Beacon: 27015",
                AccentColor = Theme.AccentOlive,
                FillColor = Theme.BgPanel
            };
            _lblModBadge = new StatusPillBadge
            {
                Text = "Checking runtime...",
                AccentColor = Theme.AccentHazard,
                FillColor = Theme.BgPanel
            };

            badgePanel.Controls.Add(_lblNetworkBadge);
            badgePanel.Controls.Add(_lblModBadge);

            _topBar.Controls.Add(_lblPageTitle);
            _topBar.Controls.Add(badgePanel);
        }

        private void SwitchPage(int index)
        {
            if (_configDirty) SaveConfig();

            for (int i = 0; i < _pages.Length; i++)
            {
                bool active = (i == index);
                _pages[i].Visible = active;
                _navButtons[i].IsActiveNav = active;
            }

            switch (index)
            {
                case 0: _lblPageTitle.Text = "Sessions"; break;
                case 1: _lblPageTitle.Text = "Host co-op session"; break;
                case 2: _lblPageTitle.Text = "Settings"; break;
                case 3: _lblPageTitle.Text = "Diagnostics"; break;
            }

            if (index == 3)
            {
                UpdateDiagnosticsTelemetry();
                RefreshAdapterLabelAsync();
            }
        }

        private void BuildLobbyPage()
        {
            _pageLobby = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = Theme.BgRoot,
                Padding = Theme.SP(0, 6, 0, 0)
            };

            _serverCard = new ModernCard
            {
                Dock = DockStyle.Fill,
                Title = "LAN & VPN games",
                Subtitle = "Listening on UDP 27015 · 0 games found"
            };

            _lobbySetupBanner = new Panel
            {
                Dock = DockStyle.Top,
                Height = Theme.S(42),
                BackColor = Theme.BgHeader,
                Padding = Theme.SP(10, 5, 10, 5),
                Visible = false
            };
            _lobbySetupBanner.Paint += (s, e) =>
            {
                using (SolidBrush bar = new SolidBrush(Theme.AccentHazard))
                    e.Graphics.FillRectangle(bar, 0, 0, Theme.S(3), _lobbySetupBanner.Height);
                using (Pen rule = new Pen(Theme.Line, Theme.SF(1)))
                    e.Graphics.DrawLine(rule, 0, _lobbySetupBanner.Height - 1, _lobbySetupBanner.Width, _lobbySetupBanner.Height - 1);
            };

            ModernButton btnLobbyOpenSettings = new ModernButton
            {
                Text = "Open Settings",
                AccessibleName = "LobbyOpenSettings",
                Dock = DockStyle.Right,
                Width = Theme.S(124),
                Variant = ButtonVariant.Secondary,
                Font = Theme.FontSmallBold
            };
            btnLobbyOpenSettings.Click += (s, e) => SwitchPage(2);

            _lblLobbySetupText = new Label
            {
                Text = "Co-op runtime is not deployed. Set your Clear Sky folder in Settings.",
                Font = Theme.FontSmall,
                ForeColor = Theme.AccentHazardHi,
                BackColor = Theme.BgHeader,
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleLeft,
                Padding = Theme.SP(6, 0, 8, 0),
                AutoEllipsis = true,
                UseMnemonic = false
            };
            _lobbySetupBanner.Controls.Add(_lblLobbySetupText);
            _lobbySetupBanner.Controls.Add(btnLobbyOpenSettings);

            _lvServers = new ListView
            {
                View = View.Details,
                FullRowSelect = true,
                GridLines = false,
                BorderStyle = BorderStyle.None,
                BackColor = Theme.BgWell,
                ForeColor = Theme.Ink,
                Font = Theme.FontRegular,
                AccessibleName = "ServerList",
                Dock = DockStyle.Fill,
                OwnerDraw = true,
                Visible = false
            };
            EnableDoubleBuffer(_lvServers);

            _lvServers.DrawColumnHeader += (s, e) =>
            {
                using (SolidBrush bg = new SolidBrush(Theme.BgRail))
                    e.Graphics.FillRectangle(bg, e.Bounds);
                using (Pen rule = new Pen(Theme.Line, Theme.SF(1)))
                {
                    e.Graphics.DrawLine(rule, e.Bounds.Left, e.Bounds.Bottom - 1, e.Bounds.Right, e.Bounds.Bottom - 1);
                    e.Graphics.DrawLine(rule, e.Bounds.Right - 1, e.Bounds.Top, e.Bounds.Right - 1, e.Bounds.Bottom);
                }
                using (SolidBrush text = new SolidBrush(Theme.InkDim))
                {
                    using (StringFormat sf = new StringFormat { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Center })
                    {
                        Rectangle r = new Rectangle(e.Bounds.Left + Theme.S(8), e.Bounds.Top, e.Bounds.Width - Theme.S(12), e.Bounds.Height);
                        e.Graphics.DrawString(e.Header.Text, Theme.FontSmallBold, text, r, sf);
                    }
                }
            };

            _lvServers.DrawItem += (s, e) => { e.DrawDefault = false; };

            _lvServers.DrawSubItem += (s, e) =>
            {
                bool selected = e.Item.Selected;
                Color bg = selected ? Theme.BgPanelRaised
                    : ((e.ItemIndex % 2 == 1) ? Theme.BgHeader : Theme.BgWell);
                using (SolidBrush brush = new SolidBrush(bg))
                    e.Graphics.FillRectangle(brush, e.Bounds);

                Color textColor = selected ? Theme.Ink : (e.ColumnIndex == 0 ? Theme.Ink : Theme.InkDim);
                Font cellFont = (e.ColumnIndex == 4) ? Theme.FontMonoSmall : Theme.FontSmall;
                using (SolidBrush text = new SolidBrush(textColor))
                {
                    using (StringFormat sf = new StringFormat { LineAlignment = StringAlignment.Center })
                    {
                        Rectangle r = new Rectangle(e.Bounds.Left + Theme.S(8), e.Bounds.Top, e.Bounds.Width - Theme.S(12), e.Bounds.Height);
                        e.Graphics.DrawString(e.SubItem.Text, cellFont, text, r, sf);
                    }
                }
                if (selected && e.ColumnIndex == 0)
                {
                    using (SolidBrush marker = new SolidBrush(Theme.AccentSignal))
                        e.Graphics.FillRectangle(marker, e.Bounds.Left, e.Bounds.Top, Theme.S(3), e.Bounds.Height);
                }
            };

            _lvServers.Columns.Add("Game", Theme.S(150));
            _lvServers.Columns.Add("Host", Theme.S(92));
            _lvServers.Columns.Add("Map", Theme.S(74));
            _lvServers.Columns.Add("Players", Theme.S(54));
            _lvServers.Columns.Add("Address", Theme.S(112));
            _lvServers.Resize += (s, e) => AdjustServerListColumns();
            _lvServers.ItemSelectionChanged += (s, e) => UpdateJoinTarget();
            _lvServers.DoubleClick += (s, e) => JoinSelectedServer();
            _lvServers.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Enter && _lvServers.SelectedItems.Count > 0)
                {
                    e.SuppressKeyPress = true;
                    JoinSelectedServer();
                }
            };

            _lblLobbyEmpty = new Label
            {
                Text = "No games found\n\nLooking for hosts on UDP 27015.\n\nStart a game on one PC, or connect directly below.",
                Font = Theme.FontMonoSmall,
                ForeColor = Theme.InkFaint,
                BackColor = Theme.BgWell,
                TextAlign = ContentAlignment.MiddleCenter,
                Dock = DockStyle.Fill,
                UseMnemonic = false
            };

            Panel listContainer = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = Theme.BgWell,
                Padding = Theme.SP(0, 0, 0, 6)
            };
            listContainer.Controls.Add(_lblLobbyEmpty);
            listContainer.Controls.Add(_lvServers);

            Panel listActionRow = new Panel
            {
                Dock = DockStyle.Bottom,
                Height = Theme.S(46),
                BackColor = Theme.BgPanel,
                Padding = Theme.SP(0, 6, 0, 0)
            };
            listActionRow.Paint += (s, e) =>
            {
                using (Pen rule = new Pen(Theme.Line, Theme.SF(1)))
                    e.Graphics.DrawLine(rule, 0, 0, listActionRow.Width, 0);
            };

            Label lblNick = new Label
            {
                Text = "Name:",
                Font = Theme.FontMicro,
                ForeColor = Theme.InkDim,
                BackColor = Theme.BgPanel,
                UseMnemonic = false,
                AutoSize = true,
                Margin = Theme.SP(0, 10, 6, 0)
            };
            _tbPlayerName = new ModernTextBox
            {
                Text = Environment.UserName,
                AccessibleName = "PlayerCallsign",
                Margin = Theme.SP(0, 3, 8, 0),
                Size = Theme.SS(124, 32)
            };
            _tbPlayerName.TextChanged += (s, e) =>
            {
                if (_lblSidebarPlayer != null) _lblSidebarPlayer.Text = "Player: " + _tbPlayerName.Text;
                _configDirty = true;
                ScheduleAutoSave();
            };
            _tbPlayerName.Leave += (s, e) => SaveConfig();

            _btnRefreshLobby = new ModernButton
            {
                Text = "Scan",
                Icon = IconType.Refresh,
                AccessibleName = "ScanLobby",
                Margin = Theme.SP(0, 3, 0, 0),
                Size = Theme.SS(84, 32),
                Variant = ButtonVariant.Secondary,
                Font = Theme.FontSmallBold
            };
            _btnRefreshLobby.Click += (s, e) => RefreshLobbyServers();

            _joinLamp = new StatusPillBadge
            {
                Text = "Idle",
                AccessibleName = "JoinLamp",
                AutoSize = true,
                MinimumSize = Theme.SS(88, 28),
                MaximumSize = Theme.SS(260, 28),
                Margin = Theme.SP(0, 5, 8, 0),
                AccentColor = Theme.InkDim,
                FillColor = Theme.BgHeader
            };

            _btnJoinSelected = new ModernButton
            {
                Text = "Join game",
                Icon = IconType.Play,
                AccessibleName = "JoinSelected",
                Size = Theme.SS(156, 32),
                Margin = Theme.SP(0, 3, 0, 0),
                Variant = ButtonVariant.PrimaryCyan,
                Font = Theme.FontSmallBold
            };
            _btnJoinSelected.Click += (s, e) => JoinSelectedServer();

            FlowLayoutPanel actionLeft = new FlowLayoutPanel
            {
                Dock = DockStyle.Left,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                BackColor = Theme.BgPanel,
                WrapContents = false
            };
            actionLeft.Controls.Add(lblNick);
            actionLeft.Controls.Add(_tbPlayerName);
            actionLeft.Controls.Add(_btnRefreshLobby);

            FlowLayoutPanel actionRight = new FlowLayoutPanel
            {
                Dock = DockStyle.Right,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                BackColor = Theme.BgPanel,
                WrapContents = false
            };
            actionRight.Controls.Add(_joinLamp);
            actionRight.Controls.Add(_btnJoinSelected);

            listActionRow.Controls.Add(actionLeft);
            listActionRow.Controls.Add(actionRight);

            _serverCard.Controls.Add(listContainer);
            _serverCard.Controls.Add(_lobbySetupBanner);
            _serverCard.Controls.Add(listActionRow);

            Panel rowSpacer = new Panel
            {
                Dock = DockStyle.Bottom,
                Height = Theme.S(8),
                BackColor = Theme.BgRoot
            };

            ModernCard directCard = new ModernCard
            {
                Dock = DockStyle.Bottom,
                Height = Theme.S(142),
                Title = "Direct connection",
                Subtitle = "IP, IP:port, or invite code (CS-...)"
            };

            FlowLayoutPanel directInputs = new FlowLayoutPanel
            {
                Dock = DockStyle.Bottom,
                Height = Theme.S(40),
                BackColor = Theme.BgPanel,
                WrapContents = false,
                Padding = Theme.SP(0, 2, 0, 0)
            };

            Label lblIp = new Label
            {
                Text = "Host:",
                Font = Theme.FontMicro,
                ForeColor = Theme.InkDim,
                BackColor = Theme.BgPanel,
                AutoSize = true,
                UseMnemonic = false,
                Margin = Theme.SP(0, 10, 4, 0)
            };
            _tbDirectIp = new ModernTextBox
            {
                Text = "127.0.0.1",
                Placeholder = "IP / CS-...",
                AccessibleName = "DirectHostInput",
                Size = Theme.SS(148, 32),
                UseMonospace = true
            };

            Label lblPort = new Label
            {
                Text = "Port:",
                Font = Theme.FontMicro,
                ForeColor = Theme.InkDim,
                BackColor = Theme.BgPanel,
                AutoSize = true,
                UseMnemonic = false,
                Margin = Theme.SP(8, 10, 4, 0)
            };
            _tbDirectPort = new ModernTextBox
            {
                Text = "27016",
                AccessibleName = "DirectPortInput",
                Size = Theme.SS(60, 32),
                UseMonospace = true
            };

            KeyEventHandler directEnterHandler = (s, e) =>
            {
                if (e.KeyCode == Keys.Enter)
                {
                    e.SuppressKeyPress = true;
                    JoinDirectServer();
                }
            };
            _tbDirectIp.KeyDown += directEnterHandler;
            _tbDirectPort.KeyDown += directEnterHandler;
            _tbDirectIp.TextChanged += (s, e) => { _configDirty = true; ScheduleAutoSave(); };
            _tbDirectIp.Leave += (s, e) => SaveConfig();
            _tbDirectPort.TextChanged += (s, e) => { _configDirty = true; ScheduleAutoSave(); };
            _tbDirectPort.Leave += (s, e) => SaveConfig();

            _btnDirectConnect = new ModernButton
            {
                Text = "Connect",
                Icon = IconType.Bolt,
                AccessibleName = "DirectConnect",
                Size = Theme.SS(108, 32),
                Margin = Theme.SP(10, 0, 0, 0),
                Variant = ButtonVariant.PrimaryCyan,
                Font = Theme.FontSmallBold
            };
            _btnDirectConnect.Click += (s, e) => JoinDirectServer();

            _btnCheckNat = new ModernButton
            {
                Text = "Check NAT",
                AccessibleName = "CheckNat",
                Size = Theme.SS(104, 32),
                Margin = Theme.SP(8, 0, 0, 0),
                Variant = ButtonVariant.Secondary,
                Font = Theme.FontSmallBold
            };
            _btnCheckNat.Click += (s, e) => RunLobbyStunCheck();

            _btnQuickRecent = new ModernButton
            {
                Text = "Recent",
                AccessibleName = "QuickRecent",
                Size = Theme.SS(78, 32),
                Margin = Theme.SP(8, 0, 0, 0),
                Variant = ButtonVariant.Secondary,
                Font = Theme.FontSmallBold,
                Visible = false
            };

            directInputs.Controls.Add(lblIp);
            directInputs.Controls.Add(_tbDirectIp);
            directInputs.Controls.Add(lblPort);
            directInputs.Controls.Add(_tbDirectPort);
            directInputs.Controls.Add(_btnDirectConnect);
            directInputs.Controls.Add(_btnCheckNat);
            directInputs.Controls.Add(_btnQuickRecent);

            _lblDirectFeedback = new Label
            {
                Text = "",
                AccessibleName = "DirectFeedbackText",
                Font = Theme.FontMonoSmall,
                ForeColor = Theme.InkDim,
                BackColor = Theme.BgPanel,
                Dock = DockStyle.Bottom,
                Height = Theme.S(22),
                TextAlign = ContentAlignment.MiddleLeft,
                AutoEllipsis = true,
                UseMnemonic = false,
                Visible = false
            };

            directCard.Controls.Add(_lblDirectFeedback);
            directCard.Controls.Add(directInputs);

            _pageLobby.Controls.Add(_serverCard);
            _pageLobby.Controls.Add(rowSpacer);
            _pageLobby.Controls.Add(directCard);
            directCard.SendToBack();
            rowSpacer.SendToBack();
            _serverCard.BringToFront();
        }

        private void BuildHostPage()
        {
            _pageHost = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = Theme.BgRoot,
                Padding = Theme.SP(0, 6, 0, 0)
            };

            ModernCard configCard = new ModernCard
            {
                Dock = DockStyle.Fill,
                Title = "Session settings",
                Subtitle = "Local server and LAN beacon options"
            };

            TableLayoutPanel table = new TableLayoutPanel
            {
                Dock = DockStyle.Top,
                Height = Theme.S(256),
                RowCount = 6,
                ColumnCount = 2,
                BackColor = Theme.BgPanel,
                Padding = Theme.SP(0, 4, 0, 0)
            };
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, Theme.SF(132)));
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            table.RowStyles.Add(new RowStyle(SizeType.Absolute, Theme.SF(40)));
            table.RowStyles.Add(new RowStyle(SizeType.Absolute, Theme.SF(40)));
            table.RowStyles.Add(new RowStyle(SizeType.Absolute, Theme.SF(40)));
            table.RowStyles.Add(new RowStyle(SizeType.Absolute, Theme.SF(34)));
            table.RowStyles.Add(new RowStyle(SizeType.Absolute, Theme.SF(38)));
            table.RowStyles.Add(new RowStyle(SizeType.Absolute, Theme.SF(52)));

            table.Controls.Add(CreateFieldLabel("Session name"), 0, 0);
            _tbHostServerName = new ModernTextBox
            {
                Text = Environment.UserName + "'s Clear Sky Campaign",
                AccessibleName = "HostServerName",
                Size = Theme.SS(320, 32)
            };
            _tbHostServerName.TextChanged += (s, e) => { _configDirty = true; ScheduleAutoSave(); };
            _tbHostServerName.Leave += (s, e) => SaveConfig();
            table.Controls.Add(_tbHostServerName, 1, 0);

            table.Controls.Add(CreateFieldLabel("Player name"), 0, 1);
            _tbHostPlayerName = new ModernTextBox
            {
                Text = Environment.UserName,
                AccessibleName = "HostCallsign",
                Size = Theme.SS(320, 32)
            };
            _tbHostPlayerName.TextChanged += (s, e) => { _configDirty = true; ScheduleAutoSave(); };
            _tbHostPlayerName.Leave += (s, e) => SaveConfig();
            table.Controls.Add(_tbHostPlayerName, 1, 1);

            table.Controls.Add(CreateFieldLabel("Port"), 0, 2);
            _nudHostPort = new TacticalPortStepper
            {
                Minimum = 1024,
                Maximum = 65535,
                Value = 27016,
                AccessibleName = "HostPort"
            };
            _nudHostPort.ValueChanged += (s, e) =>
            {
                SaveConfig();
                if (_lblHostAddressCopy != null)
                    _lblHostAddressCopy.Text = string.Format("Address: {0}:{1}", _localIp, _nudHostPort.Value);
            };
            table.Controls.Add(_nudHostPort, 1, 2);

            table.Controls.Add(CreateFieldLabel("LAN beacon"), 0, 3);
            _cbHostBroadcast = new TacticalToggle
            {
                Text = "Advertise on LAN (UDP 27015)",
                AccessibleName = "HostBroadcastToggle",
                Checked = true,
                Size = Theme.SS(360, 26),
                AccentColor = Theme.AccentOlive,
                Font = Theme.FontSmall
            };
            _cbHostBroadcast.CheckedChanged += (s, e) => SaveConfig();
            table.Controls.Add(_cbHostBroadcast, 1, 3);

            table.Controls.Add(CreateFieldLabel("Intro"), 0, 4);
            _cbHostSkipIntro = new TacticalToggle
            {
                Text = "Skip opening cutscene (-nogameintro)",
                AccessibleName = "HostSkipIntroToggle",
                Checked = false,
                Size = Theme.SS(360, 26),
                AccentColor = Theme.AccentHazard,
                Font = Theme.FontSmall
            };
            _cbHostSkipIntro.CheckedChanged += (s, e) => SaveConfig();
            table.Controls.Add(_cbHostSkipIntro, 1, 4);

            FlowLayoutPanel hostBtnRow = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                BackColor = Theme.BgPanel,
                Margin = Theme.SP(0, 6, 0, 0)
            };

            _btnStartHost = new ModernButton
            {
                Text = "Start game",
                Icon = IconType.Play,
                AccessibleName = "StartHostLobby",
                Size = Theme.SS(212, 40),
                Variant = ButtonVariant.PrimaryGreen,
                Font = Theme.FontSmallBold
            };
            _btnStartHost.Click += (s, e) => StartHostingSession();

            ModernButton btnHostFirewall = new ModernButton
            {
                Text = "Firewall",
                Icon = IconType.Shield,
                AccessibleName = "HostFirewallSetup",
                Size = Theme.SS(148, 40),
                Margin = Theme.SP(10, 0, 0, 0),
                Variant = ButtonVariant.Secondary,
                Font = Theme.FontSmallBold
            };
            btnHostFirewall.Click += (s, e) => ConfigureFirewall();

            _btnStopHostBeacon = new ModernButton
            {
                Text = "Stop beacon",
                AccessibleName = "StopHostBeacon",
                Size = Theme.SS(122, 40),
                Margin = Theme.SP(10, 0, 0, 0),
                Variant = ButtonVariant.Danger,
                Font = Theme.FontSmallBold,
                Visible = false
            };
            _btnStopHostBeacon.Click += (s, e) => StopHostBeaconManually();

            hostBtnRow.Controls.Add(_btnStartHost);
            hostBtnRow.Controls.Add(btnHostFirewall);
            hostBtnRow.Controls.Add(_btnStopHostBeacon);

            table.Controls.Add(hostBtnRow, 0, 5);
            table.SetColumnSpan(hostBtnRow, 2);

            Panel spacer = new Panel
            {
                Dock = DockStyle.Bottom,
                Height = Theme.S(8),
                BackColor = Theme.BgRoot
            };

            ModernCard liveCard = new ModernCard
            {
                Dock = DockStyle.Bottom,
                Height = Theme.S(144),
                Title = "Connection details",
                Subtitle = "Share this address with your friend"
            };

            _lblHostLiveStatus = new Label
            {
                Text = "Standby. Start the game to open the in-game lobby.",
                Font = Theme.FontMonoSmall,
                ForeColor = Theme.InkDim,
                BackColor = Theme.BgPanel,
                UseMnemonic = false,
                Dock = DockStyle.Top,
                Height = Theme.S(36),
                TextAlign = ContentAlignment.MiddleLeft,
                AutoEllipsis = true
            };

            TableLayoutPanel inviteRow = new TableLayoutPanel
            {
                Dock = DockStyle.Bottom,
                Height = Theme.S(36),
                ColumnCount = 3,
                RowCount = 1,
                BackColor = Theme.BgPanel
            };
            inviteRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            inviteRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, Theme.SF(108)));
            inviteRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, Theme.SF(170)));

            _lblHostAddressCopy = new Label
            {
                Text = string.Format("Address: {0}:27016", _localIp),
                Font = Theme.FontMonoBold,
                ForeColor = Theme.AccentHazard,
                BackColor = Theme.BgWell,
                UseMnemonic = false,
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleLeft,
                Padding = Theme.SP(8, 0, 0, 0),
                Cursor = Cursors.Hand
            };
            _lblHostAddressCopy.Click += (s, e) => CopyHostAddress();

            _btnCopyHostIp = new ModernButton
            {
                Text = "Copy IP",
                Icon = IconType.Copy,
                AccessibleName = "CopyHostIp",
                Size = Theme.SS(104, 34),
                Margin = Theme.SP(0, 1, 8, 0),
                Variant = ButtonVariant.Secondary,
                Font = Theme.FontSmallBold
            };
            _btnCopyHostIp.Click += (s, e) => CopyHostAddress();

            _btnDiscoverHostNat = new ModernButton
            {
                Text = "Copy invite code",
                Icon = IconType.Signal,
                AccessibleName = "CopyP2PInvite",
                Size = Theme.SS(164, 34),
                Margin = Theme.SP(0, 1, 0, 0),
                Variant = ButtonVariant.PrimaryCyan,
                Font = Theme.FontSmallBold
            };
            _btnDiscoverHostNat.Click += (s, e) => DiscoverAndCopyHostInvite();

            inviteRow.Controls.Add(_lblHostAddressCopy, 0, 0);
            inviteRow.Controls.Add(_btnCopyHostIp, 1, 0);
            inviteRow.Controls.Add(_btnDiscoverHostNat, 2, 0);

            liveCard.Controls.Add(inviteRow);
            liveCard.Controls.Add(_lblHostLiveStatus);

            configCard.Controls.Add(table);
            _pageHost.Controls.Add(configCard);
            _pageHost.Controls.Add(spacer);
            _pageHost.Controls.Add(liveCard);
            liveCard.SendToBack();
            spacer.SendToBack();
            configCard.BringToFront();
        }

        private void CopyHostAddress()
        {
            try
            {
                string addr = string.Format("{0}:{1}", _localIp, _nudHostPort.Value);
                Clipboard.SetText(addr);
                _btnCopyHostIp.Text = "Copied";
                SetTemporaryControlText(_btnCopyHostIp, "Copied", "Copy IP", 1000);
            }
            catch { }
        }

        private Label CreateFieldLabel(string text)
        {
            return new Label
            {
                Text = text,
                Font = Theme.FontMicro,
                ForeColor = Theme.InkFaint,
                BackColor = Theme.BgPanel,
                AutoSize = true,
                UseMnemonic = false,
                Padding = Theme.SP(0, 8, 0, 0)
            };
        }

        private void BuildSettingsPage()
        {
            _pageSettings = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = Theme.BgRoot,
                Padding = Theme.SP(0, 6, 0, 0)
            };

            ModernCard pathCard = new ModernCard
            {
                Dock = DockStyle.Top,
                Height = Theme.S(240),
                Title = "Game installation",
                Subtitle = "Clear Sky 1.5.10 + OpenXRay x64 co-op runtime"
            };

            TableLayoutPanel pathGrid = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                RowCount = 4,
                ColumnCount = 1,
                BackColor = Theme.BgPanel
            };
            pathGrid.RowStyles.Add(new RowStyle(SizeType.Absolute, Theme.SF(22)));
            pathGrid.RowStyles.Add(new RowStyle(SizeType.Absolute, Theme.SF(38)));
            pathGrid.RowStyles.Add(new RowStyle(SizeType.Absolute, Theme.SF(48)));
            pathGrid.RowStyles.Add(new RowStyle(SizeType.Absolute, Theme.SF(46)));

            Label lblPath = new Label
            {
                Text = "Game folder (contains fsgame.ltx):",
                Font = Theme.FontMicro,
                ForeColor = Theme.InkFaint,
                BackColor = Theme.BgPanel,
                UseMnemonic = false,
                AutoSize = true,
                Margin = Theme.SP(0, 4, 0, 0)
            };

            TableLayoutPanel pathInputRow = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                Height = Theme.S(36),
                ColumnCount = 3,
                RowCount = 1,
                BackColor = Theme.BgPanel
            };
            pathInputRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            pathInputRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, Theme.SF(100)));
            pathInputRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, Theme.SF(140)));

            _tbGamePath = new ModernTextBox
            {
                Dock = DockStyle.Fill,
                Margin = Theme.SP(0, 1, 8, 1),
                AccessibleName = "GamePathInput",
                UseMonospace = true
            };
            _tbGamePath.TextChanged += (s, e) =>
            {
                _configDirty = true;
                ScheduleModStatusUpdate();
                ScheduleAutoSave();
            };
            _tbGamePath.Leave += (s, e) => { UpdateModStatus(); SaveConfig(); };

            _btnBrowse = new ModernButton
            {
                Text = "Browse",
                AccessibleName = "BrowseGamePath",
                Size = Theme.SS(92, 34),
                Margin = Theme.SP(0, 1, 8, 0),
                Variant = ButtonVariant.Secondary,
                Font = Theme.FontSmallBold
            };
            _btnBrowse.Click += (s, e) => BrowseGamePath();

            _btnRedetect = new ModernButton
            {
                Text = "Auto-detect",
                Icon = IconType.Refresh,
                AccessibleName = "AutoDetectGame",
                Size = Theme.SS(122, 34),
                Margin = Theme.SP(0, 1, 0, 0),
                Variant = ButtonVariant.Secondary,
                Font = Theme.FontSmallBold
            };
            _btnRedetect.Click += (s, e) => ReDetectGame();

            pathInputRow.Controls.Add(_tbGamePath, 0, 0);
            pathInputRow.Controls.Add(_btnBrowse, 1, 0);
            pathInputRow.Controls.Add(_btnRedetect, 2, 0);

            _lblSettingsModStatus = new Label
            {
                Text = "Checking status...",
                Font = Theme.FontMonoSmall,
                ForeColor = Theme.AccentHazard,
                BackColor = Theme.BgPanel,
                UseMnemonic = false,
                AutoSize = true,
                MaximumSize = Theme.SS(700, 40),
                Margin = Theme.SP(0, 6, 0, 0)
            };

            FlowLayoutPanel deployBtnPanel = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                BackColor = Theme.BgPanel,
                Margin = Theme.SP(0, 2, 0, 0)
            };
            _btnDeployMod = new ModernButton
            {
                Text = "Deploy runtime",
                Icon = IconType.Gear,
                AccessibleName = "DeployModFiles",
                Size = Theme.SS(240, 40),
                Variant = ButtonVariant.PrimaryCyan,
                Font = Theme.FontSmallBold
            };
            _btnDeployMod.Click += (s, e) => DeployModFiles();
            deployBtnPanel.Controls.Add(_btnDeployMod);

            pathGrid.Controls.Add(lblPath, 0, 0);
            pathGrid.Controls.Add(pathInputRow, 0, 1);
            pathGrid.Controls.Add(_lblSettingsModStatus, 0, 2);
            pathGrid.Controls.Add(deployBtnPanel, 0, 3);
            pathCard.Controls.Add(pathGrid);

            Panel spacer = new Panel
            {
                Dock = DockStyle.Top,
                Height = Theme.S(8),
                BackColor = Theme.BgRoot
            };

            ModernCard prefCard = new ModernCard
            {
                Dock = DockStyle.Fill,
                Title = "Preferences",
                Subtitle = "Startup options, folders and firewall"
            };

            TableLayoutPanel prefGrid = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                RowCount = 2,
                ColumnCount = 1,
                BackColor = Theme.BgPanel
            };
            prefGrid.RowStyles.Add(new RowStyle(SizeType.Absolute, Theme.SF(36)));
            prefGrid.RowStyles.Add(new RowStyle(SizeType.Absolute, Theme.SF(44)));

            _cbGlobalSkipIntro = new TacticalToggle
            {
                Text = "Skip introductory cutscenes (-nogameintro)",
                AccessibleName = "GlobalSkipIntroToggle",
                Checked = false,
                Size = Theme.SS(520, 28),
                AccentColor = Theme.AccentHazard,
                Font = Theme.FontSmall,
                Margin = Theme.SP(0, 4, 0, 0)
            };
            _cbGlobalSkipIntro.CheckedChanged += (s, e) => SaveConfig();

            FlowLayoutPanel quickRow = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                BackColor = Theme.BgPanel,
                WrapContents = false,
                Margin = Theme.SP(0, 4, 0, 0)
            };
            _btnOpenGameFolder = new ModernButton
            {
                Text = "Open game folder",
                Icon = IconType.Folder,
                AccessibleName = "OpenGameFolder",
                Size = Theme.SS(172, 36),
                Variant = ButtonVariant.Secondary,
                Font = Theme.FontSmallBold
            };
            _btnOpenGameFolder.Click += (s, e) => OpenGameFolder();

            _btnOpenLogsFolder = new ModernButton
            {
                Text = "Open logs & saves",
                Icon = IconType.Folder,
                AccessibleName = "OpenLogsFolder",
                Size = Theme.SS(174, 36),
                Margin = Theme.SP(8, 0, 0, 0),
                Variant = ButtonVariant.Secondary,
                Font = Theme.FontSmallBold
            };
            _btnOpenLogsFolder.Click += (s, e) => OpenLogsFolder();

            _btnFirewall = new ModernButton
            {
                Text = "Firewall",
                Icon = IconType.Shield,
                AccessibleName = "FirewallSetup",
                Size = Theme.SS(158, 36),
                Margin = Theme.SP(8, 0, 0, 0),
                Variant = ButtonVariant.Secondary,
                Font = Theme.FontSmallBold
            };
            _btnFirewall.Click += (s, e) => ConfigureFirewall();

            quickRow.Controls.Add(_btnOpenGameFolder);
            quickRow.Controls.Add(_btnOpenLogsFolder);
            quickRow.Controls.Add(_btnFirewall);

            prefGrid.Controls.Add(_cbGlobalSkipIntro, 0, 0);
            prefGrid.Controls.Add(quickRow, 0, 1);
            prefCard.Controls.Add(prefGrid);

            _pageSettings.Controls.Add(prefCard);
            _pageSettings.Controls.Add(spacer);
            _pageSettings.Controls.Add(pathCard);
            pathCard.SendToBack();
            spacer.SendToBack();
            prefCard.BringToFront();
        }

        private void BuildDiagnosticsPage()
        {
            _pageDiag = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = Theme.BgRoot,
                Padding = Theme.SP(0, 6, 0, 0)
            };

            ModernCard card = new ModernCard
            {
                Dock = DockStyle.Fill,
                Title = "System & logs",
                Subtitle = "Collect logs, dumps and saves into one archive"
            };

            Label lblDesc = new Label
            {
                Text = "Desync, crash, or a stuck quest? Create a diagnostic archive.\n" +
                       "The archive includes recent logs, minidumps, user.ltx and saves.",
                Font = Theme.FontSmall,
                ForeColor = Theme.InkDim,
                BackColor = Theme.BgPanel,
                UseMnemonic = false,
                Dock = DockStyle.Top,
                Height = Theme.S(44),
                Padding = Theme.SP(0, 4, 0, 0)
            };

            Panel diagFooter = new Panel
            {
                Dock = DockStyle.Bottom,
                Height = Theme.S(86),
                BackColor = Theme.BgPanel
            };

            FlowLayoutPanel diagButtons = new FlowLayoutPanel
            {
                Dock = DockStyle.Top,
                Height = Theme.S(46),
                BackColor = Theme.BgPanel,
                WrapContents = false
            };
            _btnGenerateDiag = new ModernButton
            {
                Text = "Generate archive",
                Icon = IconType.Wrench,
                AccessibleName = "GenerateDiagZip",
                Size = Theme.SS(232, 40),
                Variant = ButtonVariant.PrimaryCyan,
                Font = Theme.FontSmallBold
            };
            _btnGenerateDiag.Click += (s, e) => CollectDiagnostics();

            string existingDiagDir = Path.Combine(GetBaseDir(), "diagnostics");
            _btnOpenDiagFolder = new ModernButton
            {
                Text = "Open diagnostics",
                Icon = IconType.Folder,
                AccessibleName = "OpenDiagFolder",
                Size = Theme.SS(172, 40),
                Margin = Theme.SP(10, 0, 0, 0),
                Variant = ButtonVariant.Secondary,
                Font = Theme.FontSmallBold,
                Visible = Directory.Exists(existingDiagDir)
            };
            _btnOpenDiagFolder.Click += (s, e) =>
            {
                string diagDir = Path.Combine(GetBaseDir(), "diagnostics");
                if (Directory.Exists(diagDir)) Process.Start("explorer.exe", diagDir);
            };
            diagButtons.Controls.Add(_btnGenerateDiag);
            diagButtons.Controls.Add(_btnOpenDiagFolder);

            _lblDiagStatus = new Label
            {
                Text = "Ready to create a diagnostic archive.",
                AccessibleName = "DiagStatusText",
                Font = Theme.FontMonoSmall,
                ForeColor = Theme.InkDim,
                BackColor = Theme.BgPanel,
                UseMnemonic = false,
                Location = Theme.PT(0, 52),
                AutoSize = true
            };

            diagFooter.Controls.Add(_lblDiagStatus);
            diagFooter.Controls.Add(diagButtons);

            Panel telemetryWrapper = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = Theme.BgPanel,
                Padding = Theme.SP(0, 6, 0, 0)
            };

            Panel telemetryBox = new Panel
            {
                Dock = DockStyle.Fill,
                Padding = Theme.SP(16, 14, 14, 14),
                BackColor = Theme.BgWell
            };
            telemetryBox.Paint += (s, e) =>
            {
                using (Pen edge = new Pen(Theme.Line, Theme.SF(1)))
                    e.Graphics.DrawRectangle(edge, 0, 0, telemetryBox.Width - 1, telemetryBox.Height - 1);
            };

            _lblDiagTelemetry = new Label
            {
                Text = "Reading system telemetry...",
                AccessibleName = "DiagTelemetryText",
                Font = Theme.FontMonoSmall,
                ForeColor = Theme.InkDim,
                BackColor = Theme.BgWell,
                UseMnemonic = false,
                Dock = DockStyle.Fill
            };
            telemetryBox.Controls.Add(_lblDiagTelemetry);
            telemetryWrapper.Controls.Add(telemetryBox);

            card.Controls.Add(telemetryWrapper);
            card.Controls.Add(diagFooter);
            card.Controls.Add(lblDesc);

            _pageDiag.Controls.Add(card);
        }

        private void UpdateDiagnosticsTelemetry()
        {
            if (_lblDiagTelemetry == null) return;
            string gameNorm = ModDeployer.NormalizeGamePath(_tbGamePath != null ? _tbGamePath.Text : "");
            string runtimeRoot = ModDeployer.ResolveRuntimeRoot(gameNorm);
            bool isoReady = !string.IsNullOrEmpty(gameNorm) && ModDeployer.IsIsolatedRuntimeReady(gameNorm);
            bool modReady = isoReady || (!string.IsNullOrEmpty(gameNorm) && ModDeployer.IsModInstalled(gameNorm));
            string appDataDir = !string.IsNullOrEmpty(runtimeRoot) ? ModDeployer.ResolveEffectiveAppDataDir(runtimeRoot) : "N/A";
            string logsDir = !string.IsNullOrEmpty(appDataDir) && appDataDir != "N/A" ? Path.Combine(appDataDir, "logs") : "N/A";
            string gameExe = !string.IsNullOrEmpty(runtimeRoot) ? SessionLauncher.ResolveGameExecutable(runtimeRoot) : "";
            string gameExeLabel = string.IsNullOrEmpty(gameExe)
                ? "<missing>"
                : Path.GetFileName(gameExe);
            if (gameExeLabel.Equals("xrEngine.exe", StringComparison.OrdinalIgnoreCase))
                gameExeLabel += " (FALLBACK - own exe missing)";
            _lblDiagTelemetry.Text = string.Format(
                "PLAYER NAME   : {0}\n" +
                "NETWORK UPLINK: {1}\n" +
                "VANILLA GAME  : {2}\n" +
                "CO-OP RUNTIME : {3}\n" +
                "GAME EXE      : {4}\n" +
                "MOD STATUS    : {5}\n" +
                "LOGS PATH     : {6}\n" +
                "CONFIG INI    : {7}",
                _tbPlayerName != null ? _tbPlayerName.Text : Environment.UserName,
                _cachedAdapterLabel,
                string.IsNullOrEmpty(gameNorm) ? "<not set>" : gameNorm,
                string.IsNullOrEmpty(runtimeRoot) ? "<not set>" : runtimeRoot,
                gameExeLabel,
                isoReady ? "Isolated runtime ready (OpenXRay x64 + coopnet)" : (modReady ? "Legacy runtime ready (OpenXRay x64 + coopnet)" : "Not deployed"),
                logsDir,
                LauncherConfig.GetConfigPath());
        }

        private void AdjustServerListColumns()
        {
            if (_lvServers == null || _lvServers.Columns.Count < 5 || _lvServers.Width <= Theme.S(400)) return;
            int fixedWidth = Theme.S(95) + Theme.S(80) + Theme.S(55) + Theme.S(125);
            int nameWidth = Math.Max(Theme.S(130), _lvServers.ClientSize.Width - fixedWidth);
            _lvServers.Columns[0].Width = nameWidth;
        }

        private void UpdateQuickRecentButton()
        {
            if (_btnQuickRecent == null || _config == null || _config.RecentServers == null) return;
            if (_config.RecentServers.Count == 0)
            {
                _btnQuickRecent.Visible = false;
                return;
            }
            _btnQuickRecent.Text = _config.RecentServers.Count > 1
                ? string.Format("Recent ({0})", _config.RecentServers.Count)
                : "Last IP";
            _btnQuickRecent.AccessibleDescription = _config.RecentServers[0];
            _btnQuickRecent.Visible = true;
        }

        private void ShowQuickRecentMenu()
        {
            if (_config == null || _config.RecentServers == null || _config.RecentServers.Count == 0) return;
            if (_config.RecentServers.Count == 1)
            {
                ApplyDirectTarget(_config.RecentServers[0]);
                return;
            }

            ContextMenuStrip menu = new ContextMenuStrip
            {
                BackColor = Theme.BgPanelRaised,
                ForeColor = Theme.Ink,
                ShowImageMargin = false
            };
            foreach (string entry in _config.RecentServers)
            {
                string captured = entry;
                ToolStripMenuItem item = new ToolStripMenuItem(captured)
                {
                    BackColor = Theme.BgPanelRaised,
                    ForeColor = Theme.Ink,
                    Font = Theme.FontMonoSmall
                };
                item.Click += (s, e) => ApplyDirectTarget(captured);
                menu.Items.Add(item);
            }
            menu.Show(_btnQuickRecent, new Point(0, _btnQuickRecent.Height + 2));
        }

        private void ApplyDirectTarget(string entry)
        {
            string ip;
            int port;
            if (NatTraversalService.TryDecodeTarget(entry, 27016, out ip, out port))
            {
                _tbDirectIp.Text = ip;
                _tbDirectPort.Text = port.ToString();
            }
        }

        private void InitializeLogic()
        {
            _config = LauncherConfig.Load();
            if (!string.IsNullOrEmpty(_config.PlayerName))
            {
                _tbPlayerName.Text = _config.PlayerName;
                _lblSidebarPlayer.Text = "Player: " + _config.PlayerName;
            }
            if (!string.IsNullOrEmpty(_config.DirectIp)) _tbDirectIp.Text = _config.DirectIp;
            if (!string.IsNullOrEmpty(_config.DirectPort)) _tbDirectPort.Text = _config.DirectPort;
            if (!string.IsNullOrEmpty(_config.HostServerName)) _tbHostServerName.Text = _config.HostServerName;
            if (!string.IsNullOrEmpty(_config.HostPlayerName)) _tbHostPlayerName.Text = _config.HostPlayerName;
            if (_config.HostPort >= _nudHostPort.Minimum && _config.HostPort <= _nudHostPort.Maximum)
                _nudHostPort.Value = _config.HostPort;
            _cbHostBroadcast.Checked = _config.HostBroadcast;
            _cbHostSkipIntro.Checked = _config.HostSkipIntro;
            _cbGlobalSkipIntro.Checked = _config.GlobalSkipIntro;
            _configDirty = false;

            if (_btnQuickRecent != null)
            {
                _btnQuickRecent.Click += (s, e) => ShowQuickRecentMenu();
                UpdateQuickRecentButton();
            }

            if (!string.IsNullOrEmpty(_config.GamePath) && Directory.Exists(_config.GamePath))
            {
                _gamePath = _config.GamePath;
                _tbGamePath.Text = _gamePath;
                UpdateModStatus();
            }
            else
            {
                _gamePath = GameLocator.DetectGamePath();
                if (!string.IsNullOrEmpty(_gamePath))
                {
                    _tbGamePath.Text = _gamePath;
                    UpdateModStatus();
                    SaveConfig();
                }
                else
                {
                    _lblSettingsModStatus.Text = "Game not automatically detected. Please browse for game folder.";
                    _lblSettingsModStatus.ForeColor = Theme.AccentHazard;
                    SetRuntimeStatus("No game path", Theme.AccentAlert, false);
                    UpdateLobbySetupBanner(false, false);
                }
            }

            _lblHostAddressCopy.Text = string.Format("Address: {0}:{1}", _localIp, _nudHostPort.Value);
            UpdateDiagnosticsTelemetry();
            RefreshAdapterLabelAsync();

            _beaconService = new LobbyBeaconService();
            _beaconService.OnServerUpdated += OnLobbyServerUpdated;
            _beaconService.OnServerRemoved += OnLobbyServerRemoved;
            if (!_beaconService.StartListener())
            {
                _lblNetworkBadge.Text = "Beacon port busy";
                _lblNetworkBadge.AccentColor = Theme.AccentHazard;
                _lblNetworkBadge.FillColor = Theme.BgHeader;
            }
            UpdateServerSubtitle();

            _procMonitorTimer = new Timer { Interval = 1500 };
            _procMonitorTimer.Tick += (s, e) => CheckTrackedProcesses();
            _procMonitorTimer.Start();
        }

        private void RefreshAdapterLabelAsync()
        {
            System.Threading.ThreadPool.QueueUserWorkItem(_ =>
            {
                string ip = NetworkHelper.GetLocalIpAddress();
                string label = NetworkHelper.GetActiveAdapterLabel();
                if (!IsDisposed && IsHandleCreated)
                {
                    BeginInvoke((Action)(() =>
                    {
                        _localIp = ip;
                        _cachedAdapterLabel = label;
                        if (_lblSidebarIp != null && !_lblSidebarIp.IsDisposed)
                        {
                            _lblSidebarIp.Text = "IP: " + _localIp;
                            if (_toolTip != null) _toolTip.SetToolTip(_lblSidebarIp, label);
                        }
                        if (_lblSidebarAdapter != null && !_lblSidebarAdapter.IsDisposed)
                        {
                            int parenStart = label.IndexOf('(');
                            int parenEnd = label.LastIndexOf(')');
                            string adapterOnly = (parenStart >= 0 && parenEnd > parenStart)
                                ? label.Substring(parenStart + 1, parenEnd - parenStart - 1)
                                : label;
                            _lblSidebarAdapter.Text = "Net: " + adapterOnly;
                            if (_toolTip != null) _toolTip.SetToolTip(_lblSidebarAdapter, label);
                        }
                        if (_lblHostAddressCopy != null && !_lblHostAddressCopy.IsDisposed &&
                            _lblHostAddressCopy.Text.StartsWith("Address:", StringComparison.Ordinal))
                        {
                            _lblHostAddressCopy.Text = string.Format("Address: {0}:{1}", _localIp, _nudHostPort != null ? _nudHostPort.Value : 27016);
                        }
                        if (_pageDiag != null && _pageDiag.Visible) UpdateDiagnosticsTelemetry();
                    }));
                }
            });
        }

        private void ScheduleModStatusUpdate()
        {
            if (_modStatusTimer == null)
            {
                _modStatusTimer = new Timer { Interval = 250 };
                _modStatusTimer.Tick += (s, e) =>
                {
                    _modStatusTimer.Stop();
                    UpdateModStatus();
                };
            }
            _modStatusTimer.Stop();
            _modStatusTimer.Start();
        }

        private void UpdateLobbySetupBanner(bool ready, bool ownExeMissing)
        {
            if (_lobbySetupBanner == null || _lblLobbySetupText == null) return;
            if (!ready)
            {
                _lblLobbySetupText.Text = "Co-op runtime is not deployed. Set your Clear Sky folder in Settings before joining or hosting.";
                _lobbySetupBanner.Visible = true;
            }
            else if (ownExeMissing)
            {
                _lblLobbySetupText.Text = "Using fallback xrEngine.exe because ClearSkyCoopGame.exe is missing. Redeploy runtime in Settings.";
                _lobbySetupBanner.Visible = true;
            }
            else
            {
                _lobbySetupBanner.Visible = false;
            }
        }

        private static bool OwnGameExecutableMissing(string rawGamePath)
        {
            string runtimeRoot = ModDeployer.ResolveRuntimeRoot(rawGamePath);
            if (string.IsNullOrEmpty(runtimeRoot) || !Directory.Exists(runtimeRoot)) return false;
            return !File.Exists(Path.Combine(runtimeRoot, @"bin\x64\ClearSkyCoopGame.exe"));
        }

        private void UpdateModStatus()
        {
            string norm = ModDeployer.NormalizeGamePath(_tbGamePath.Text);
            if (string.IsNullOrEmpty(norm))
            {
                _lblSettingsModStatus.Text = "No game folder selected.";
                _lblSettingsModStatus.ForeColor = Theme.AccentAlert;
                _lblModBadge.Text = "No game path";
                _lblModBadge.AccentColor = Theme.AccentAlert;
                _lblModBadge.FillColor = Theme.BgHeader;
                SetRuntimeStatus("No game path", Theme.AccentAlert, false);
                if (_btnDeployMod != null) { _btnDeployMod.Variant = ButtonVariant.PrimaryCyan; _btnDeployMod.Invalidate(); }
                UpdateLobbySetupBanner(false, false);
                return;
            }

            if (ModDeployer.IsIsolatedRuntimeReady(norm))
            {
                bool ownExeMissing = OwnGameExecutableMissing(norm);
                _lblSettingsModStatus.Text = ownExeMissing
                    ? "Isolated runtime ready, but own game exe missing: xrEngine.exe fallback. Click 'Deploy runtime'."
                    : "Isolated co-op runtime ready: " + ModDeployer.GetIsolatedRuntimeDir() + " (vanilla files untouched)";
                _lblSettingsModStatus.ForeColor = ownExeMissing ? Theme.AccentHazard : Theme.AccentOlive;
                _lblModBadge.Text = ownExeMissing ? "Fallback exe" : "Runtime ready";
                _lblModBadge.AccentColor = ownExeMissing ? Theme.AccentHazard : Theme.AccentOlive;
                _lblModBadge.FillColor = Theme.BgHeader;
                SetRuntimeStatus(ownExeMissing ? "Fallback exe (own exe missing)" : "Isolated runtime ready",
                    ownExeMissing ? Theme.AccentHazard : Theme.AccentOlive, true);
                if (_btnDeployMod != null)
                {
                    _btnDeployMod.Variant = ownExeMissing ? ButtonVariant.PrimaryCyan : ButtonVariant.Secondary;
                    _btnDeployMod.Text = ownExeMissing ? "Deploy runtime" : "Redeploy runtime";
                    _btnDeployMod.Invalidate();
                }
                UpdateLobbySetupBanner(true, ownExeMissing);
            }
            else if (ModDeployer.IsModInstalled(norm))
            {
                _lblSettingsModStatus.Text = "Co-op files installed (OpenXRay x64 binaries and scripts found)";
                _lblSettingsModStatus.ForeColor = Theme.AccentSignal;
                _lblModBadge.Text = "Ready";
                _lblModBadge.AccentColor = Theme.AccentSignal;
                _lblModBadge.FillColor = Theme.BgHeader;
                SetRuntimeStatus("Legacy runtime ready", Theme.AccentSignal, true);
                if (_btnDeployMod != null) { _btnDeployMod.Variant = ButtonVariant.Secondary; _btnDeployMod.Text = "Redeploy runtime"; _btnDeployMod.Invalidate(); }
                UpdateLobbySetupBanner(true, false);
            }
            else
            {
                _lblSettingsModStatus.Text = "Co-op binaries are missing. Use Deploy runtime.";
                _lblSettingsModStatus.ForeColor = Theme.AccentHazard;
                _lblModBadge.Text = "Not deployed";
                _lblModBadge.AccentColor = Theme.AccentHazard;
                _lblModBadge.FillColor = Theme.BgHeader;
                SetRuntimeStatus("Not deployed", Theme.AccentHazard, false);
                if (_btnDeployMod != null) { _btnDeployMod.Variant = ButtonVariant.PrimaryCyan; _btnDeployMod.Text = "Deploy runtime"; _btnDeployMod.Invalidate(); }
                UpdateLobbySetupBanner(false, false);
            }
        }

        private void SetRuntimeStatus(string value, Color color, bool ready) { }

        private void OnLobbyServerUpdated(LobbyServerInfo server)
        {
            if (this.InvokeRequired)
            {
                this.BeginInvoke(new Action<LobbyServerInfo>(OnLobbyServerUpdated), server);
                return;
            }

            _lblLobbyEmpty.Visible = false;
            _lvServers.Visible = true;

            string key = server.IP + ":" + server.Port;
            ListViewItem item = null;
            foreach (ListViewItem existing in _lvServers.Items)
            {
                if (existing.Tag as string == key)
                {
                    item = existing;
                    break;
                }
            }

            if (item == null)
            {
                item = new ListViewItem(server.ServerName);
                item.SubItems.Add(server.HostName);
                item.SubItems.Add(server.Level);
                item.SubItems.Add(string.Format("{0}/{1}", server.CurrentPlayers, server.MaxPlayers));
                item.SubItems.Add(key);
                item.Tag = key;
                _lvServers.Items.Add(item);
            }
            else
            {
                item.Text = server.ServerName;
                item.SubItems[1].Text = server.HostName;
                item.SubItems[2].Text = server.Level;
                item.SubItems[3].Text = string.Format("{0}/{1}", server.CurrentPlayers, server.MaxPlayers);
            }

            UpdateServerSubtitle();
            UpdateJoinTarget();
        }

        private void OnLobbyServerRemoved(string key)
        {
            if (this.InvokeRequired)
            {
                this.BeginInvoke(new Action<string>(OnLobbyServerRemoved), key);
                return;
            }

            for (int i = _lvServers.Items.Count - 1; i >= 0; i--)
            {
                if (_lvServers.Items[i].Tag as string == key)
                {
                    _lvServers.Items.RemoveAt(i);
                }
            }

            if (_lvServers.Items.Count == 0)
            {
                _lblLobbyEmpty.Visible = true;
                _lvServers.Visible = false;
            }

            UpdateServerSubtitle();
            UpdateJoinTarget();
        }

        private void UpdateServerSubtitle()
        {
            if (_serverCard == null) return;
            int count = _lvServers != null ? _lvServers.Items.Count : 0;
            bool listening = _beaconService != null && _beaconService.IsListening;
            if (!listening && count == 0)
                _serverCard.Subtitle = "UDP 27015 busy — use Direct connection below";
            else
                _serverCard.Subtitle = string.Format("UDP 27015 · {0} {1} found (F5 rescan)", count, count == 1 ? "game" : "games");
        }

        private void SetTemporaryControlText(Control ctrl, string tempText, string restoreText, int delayMs)
        {
            if (ctrl == null || ctrl.IsDisposed) return;
            ctrl.Text = tempText;
            Timer t = new Timer { Interval = delayMs };
            _ephemeralTimers.Add(t);
            t.Tick += (s, e) =>
            {
                t.Stop();
                _ephemeralTimers.Remove(t);
                t.Dispose();
                if (!ctrl.IsDisposed) ctrl.Text = restoreText;
            };
            t.Start();
        }

        private void ShowDirectFeedback(string text, Color color)
        {
            if (_lblDirectFeedback == null) return;
            _lblDirectFeedback.Text = text ?? "";
            _lblDirectFeedback.ForeColor = color;
            _lblDirectFeedback.Visible = !string.IsNullOrEmpty(text);
        }

        private void RefreshLobbyServers()
        {
            if (_pages != null && _pages.Length > 0 && !_pageLobby.Visible)
            {
                SwitchPage(0);
            }

            _lvServers.BeginUpdate();
            _lvServers.Items.Clear();

            if (_beaconService != null)
            {
                List<LobbyServerInfo> active = _beaconService.GetActiveServers();
                if (active.Count > 0)
                {
                    _lblLobbyEmpty.Visible = false;
                    _lvServers.Visible = true;
                    foreach (var s in active)
                    {
                        OnLobbyServerUpdated(s);
                    }
                }
                else
                {
                    _lblLobbyEmpty.Visible = true;
                    _lvServers.Visible = false;
                }
            }
            else
            {
                _lblLobbyEmpty.Visible = true;
                _lvServers.Visible = false;
            }
            _lvServers.EndUpdate();
            UpdateServerSubtitle();
            UpdateJoinTarget();

            if (_btnRefreshLobby != null)
            {
                bool listening = _beaconService != null && _beaconService.IsListening;
                SetTemporaryControlText(_btnRefreshLobby, listening ? "Refreshed" : "Port busy", "Scan", 750);
            }
        }

        private void UpdateJoinTarget()
        {
            if (_btnJoinSelected == null || _joinLamp == null) return;

            ListViewItem item = _lvServers != null && _lvServers.SelectedItems.Count > 0
                ? _lvServers.SelectedItems[0]
                : null;
            string creator = item != null && item.SubItems.Count > 1 ? item.SubItems[1].Text.Trim() : "";

            if (string.IsNullOrEmpty(creator))
            {
                _btnJoinSelected.Text = "Join game";
                _btnJoinSelected.Enabled = false;
                _joinLamp.Text = "Idle";
                _joinLamp.AccentColor = Theme.InkDim;
            }
            else
            {
                _btnJoinSelected.Text = "Join " + creator;
                _btnJoinSelected.Enabled = true;
                _joinLamp.Text = "Ready to join " + creator;
                _joinLamp.AccentColor = Theme.AccentSignal;
            }
            _joinLamp.Invalidate();
        }

        private void JoinSelectedServer()
        {
            if (_lvServers.SelectedItems.Count == 0) return;

            ListViewItem item = _lvServers.SelectedItems[0];
            string address = item.Tag as string;
            if (string.IsNullOrEmpty(address)) return;

            string[] parts = address.Split(':');
            if (parts.Length < 2) return;
            string ip = parts[0];
            int port;
            if (!int.TryParse(parts[1], out port)) return;

            LaunchClient(ip, port);
        }

        private void JoinDirectServer()
        {
            string raw = _tbDirectIp.Text.Trim();
            int fallbackPort = 27016;
            int.TryParse(_tbDirectPort.Text.Trim(), out fallbackPort);
            if (fallbackPort <= 0 || fallbackPort > 65535) fallbackPort = 27016;

            string ip;
            int port;
            if (!NatTraversalService.TryDecodeTarget(raw, fallbackPort, out ip, out port))
            {
                ShowDirectFeedback("Enter a valid IP, IP:Port, or invite code (CS-...).", Theme.AccentAlertHi);
                _tbDirectIp.Focus();
                return;
            }

            ShowDirectFeedback("", Theme.InkDim);
            _tbDirectIp.Text = ip;
            _tbDirectPort.Text = port.ToString();
            LaunchClient(ip, port);
        }

        private void RunLobbyStunCheck()
        {
            if (_btnCheckNat != null) _btnCheckNat.Enabled = false;
            _lblNetworkBadge.Text = "Checking NAT...";
            ShowDirectFeedback("Querying STUN servers...", Theme.InkDim);
            System.Threading.ThreadPool.QueueUserWorkItem(_ =>
            {
                StunDiscoveryResult res = NatTraversalService.DiscoverPublicEndpoint();
                if (!IsDisposed)
                {
                    BeginInvoke((Action)(() =>
                    {
                        if (_btnCheckNat != null) _btnCheckNat.Enabled = true;
                        if (res.Success)
                        {
                            _lblNetworkBadge.Text = string.Format("NAT OK: {0}:{1}", res.PublicIp, res.PublicPort);
                            _lblNetworkBadge.AccentColor = Theme.AccentSignal;
                            ShowDirectFeedback(string.Format("Public endpoint: {0}:{1} · Code: {2} ({3})",
                                res.PublicIp, res.PublicPort, res.InviteCode, res.StunServer), Theme.AccentSignal);
                        }
                        else
                        {
                            _lblNetworkBadge.Text = "STUN unreachable";
                            _lblNetworkBadge.AccentColor = Theme.AccentHazard;
                            ShowDirectFeedback("STUN unreachable: " + res.Error, Theme.AccentHazard);
                        }
                    }));
                }
            });
        }

        private void DiscoverAndCopyHostInvite()
        {
            int port = _nudHostPort != null ? _nudHostPort.Value : 27016;
            if (_btnDiscoverHostNat != null) _btnDiscoverHostNat.Enabled = false;
            _lblHostLiveStatus.Text = "Discovering external NAT IP via STUN...";
            System.Threading.ThreadPool.QueueUserWorkItem(_ =>
            {
                StunDiscoveryResult res = NatTraversalService.DiscoverPublicEndpoint();
                if (!IsDisposed)
                {
                    BeginInvoke((Action)(() =>
                    {
                        if (_btnDiscoverHostNat != null) _btnDiscoverHostNat.Enabled = true;
                        if (res.Success)
                        {
                            _lastP2PInviteCode = NatTraversalService.EncodeInviteCode(res.PublicIp, port);
                            _lblHostAddressCopy.Text = string.Format("P2P: {0}:{1} | Code: {2}", res.PublicIp, port, _lastP2PInviteCode);
                            _lblHostLiveStatus.Text = "Invite code copied to clipboard.";
                            _lblHostLiveStatus.ForeColor = Theme.AccentSignal;
                            try { Clipboard.SetText(_lastP2PInviteCode); } catch { }
                        }
                        else
                        {
                            _lastP2PInviteCode = NatTraversalService.EncodeInviteCode(_localIp, port);
                            _lblHostAddressCopy.Text = string.Format("Local: {0}:{1} | Code: {2}", _localIp, port, _lastP2PInviteCode ?? "n/a");
                            _lblHostLiveStatus.Text = "STUN unreachable; copied LAN Invite Code.";
                            try { if (!string.IsNullOrEmpty(_lastP2PInviteCode)) Clipboard.SetText(_lastP2PInviteCode); } catch { }
                        }
                    }));
                }
            });
        }

        private void CheckTrackedProcesses()
        {
            if (_hostedProcess != null)
            {
                try
                {
                    if (_hostedProcess.HasExited)
                    {
                        _hostedProcess.Dispose();
                        _hostedProcess = null;
                        if (_beaconService != null) _beaconService.StopBroadcaster();
                        if (_btnStopHostBeacon != null) _btnStopHostBeacon.Visible = false;
                        if (_btnStartHost != null) _btnStartHost.Text = "Start game";
                        if (_lblHostLiveStatus != null)
                        {
                            _lblHostLiveStatus.Text = "Standby. Start the game to open the in-game lobby.";
                            _lblHostLiveStatus.ForeColor = Theme.TextSecondary;
                        }
                    }
                }
                catch { _hostedProcess = null; }
            }

            if (_clientProcess != null)
            {
                try
                {
                    if (_clientProcess.HasExited)
                    {
                        _clientProcess.Dispose();
                        _clientProcess = null;
                        if (_lblNetworkBadge != null)
                        {
                            _lblNetworkBadge.Text = (_beaconService != null && _beaconService.IsListening) ? "Beacon: 27015" : "Beacon port busy";
                            _lblNetworkBadge.AccentColor = (_beaconService != null && _beaconService.IsListening) ? Theme.AccentSignal : Theme.AccentHazard;
                            _lblNetworkBadge.FillColor = Theme.BgHeader;
                        }
                    }
                }
                catch { _clientProcess = null; }
            }
        }

        private void StopHostBeaconManually()
        {
            if (_beaconService != null) _beaconService.StopBroadcaster();
            if (_btnStopHostBeacon != null) _btnStopHostBeacon.Visible = false;
            if (_lblHostLiveStatus != null)
            {
                _lblHostLiveStatus.Text = _hostedProcess != null
                    ? "Session running cleanly without LAN beacon broadcast."
                    : "Standby. Beacon broadcast stopped.";
                _lblHostLiveStatus.ForeColor = Theme.TextSecondary;
            }
        }

        private void LaunchClient(string ip, int port)
        {
            SaveConfig();
            if (_config != null)
            {
                _config.AddRecentServer(ip, port);
                _config.Save();
                UpdateQuickRecentButton();
            }

            string gamePath = _tbGamePath.Text;
            if (!ModDeployer.IsModOrIsolatedReady(gamePath))
            {
                MessageBox.Show("Co-op runtime is not prepared yet. Please click 'Deploy runtime' under Settings.",
                    "Runtime Not Prepared", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                SwitchPage(2);
                return;
            }

            string playerName = _tbPlayerName.Text.Trim();
            string error;
            bool skipIntro = _cbGlobalSkipIntro != null && _cbGlobalSkipIntro.Checked;
            Process proc = SessionLauncher.StartClient(gamePath, ip, port, playerName, skipIntro, out error);
            if (proc != null)
            {
                if (_clientProcess != null) { try { _clientProcess.Dispose(); } catch { } }
                _clientProcess = proc;
                _lblNetworkBadge.Text = string.Format("UPLINK: {0}:{1}", ip, port);
                _lblNetworkBadge.AccentColor = Theme.AccentSignal;
                _lblNetworkBadge.FillColor = Theme.BgPanel;
            }
            else
            {
                MessageBox.Show("Failed to launch client: " + error, "Launch Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void StartHostingSession()
        {
            SaveConfig();

            string gamePath = _tbGamePath.Text;
            if (!ModDeployer.IsModOrIsolatedReady(gamePath))
            {
                MessageBox.Show("Co-op runtime is not prepared yet. Please click 'Deploy runtime' under Settings.",
                    "Runtime Not Prepared", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                SwitchPage(2);
                return;
            }

            int port = _nudHostPort.Value;
            string serverName = _tbHostServerName.Text.Trim();
            string hostName = _tbHostPlayerName.Text.Trim();

            string error;
            bool skipIntro = (_cbHostSkipIntro != null && _cbHostSkipIntro.Checked) ||
                             (_cbGlobalSkipIntro != null && _cbGlobalSkipIntro.Checked);
            Process proc = SessionLauncher.StartHost(gamePath, port, hostName, skipIntro, out error);
            if (proc != null)
            {
                if (_hostedProcess != null) { try { _hostedProcess.Dispose(); } catch { } }
                _hostedProcess = proc;

                if (_cbHostBroadcast.Checked)
                {
                    LobbyServerInfo hostInfo = new LobbyServerInfo
                    {
                        ServerName = serverName,
                        HostName = hostName,
                        Port = port,
                        Level = "marsh",
                        CurrentPlayers = 1,
                        MaxPlayers = 4
                    };
                    _beaconService.StartBroadcaster(hostInfo);
                    if (_btnStopHostBeacon != null) _btnStopHostBeacon.Visible = true;
                }

                if (_btnStartHost != null) _btnStartHost.Text = "Restart game";
                bool ownExeMissing = OwnGameExecutableMissing(gamePath);
                _lblHostLiveStatus.Text = ownExeMissing
                    ? string.Format("Game running (PID {0}) on UDP port {1}. WARNING: fallback xrEngine.exe - own game exe missing; use Deploy runtime.", proc.Id, port)
                    : string.Format("Game running (PID {0}) on UDP port {1}. Choose a skin and ready up in Clear Sky.", proc.Id, port);
                _lblHostLiveStatus.ForeColor = ownExeMissing ? Theme.AccentHazard : Theme.AccentSignal;
                _lblHostAddressCopy.Text = string.Format("Address: {0}:{1} (share with your friend)", _localIp, port);
            }
            else
            {
                MessageBox.Show("Failed to start host: " + error, "Launch Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void BrowseGamePath()
        {
            using (FolderBrowserDialog fbd = new FolderBrowserDialog())
            {
                fbd.Description = "Select S.T.A.L.K.E.R. Clear Sky installation folder (containing fsgame.ltx)";
                if (fbd.ShowDialog() == DialogResult.OK)
                {
                    _tbGamePath.Text = ModDeployer.NormalizeGamePath(fbd.SelectedPath);
                    UpdateModStatus();
                    SaveConfig();
                }
            }
        }

        private void ReDetectGame()
        {
            string path = GameLocator.DetectGamePath();
            if (!string.IsNullOrEmpty(path))
            {
                _tbGamePath.Text = path;
                UpdateModStatus();
                SaveConfig();
                MessageBox.Show("Game detected at:\n" + path, "Game Found", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            else
            {
                MessageBox.Show("Could not automatically locate Clear Sky. Please select the folder manually.", "Not Found", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private void DeployModFiles()
        {
            string raw = _tbGamePath.Text;
            string norm = ModDeployer.NormalizeGamePath(raw);
            if (!string.IsNullOrEmpty(norm) && norm != raw)
            {
                _tbGamePath.Text = norm;
            }

            string targetPath = _tbGamePath.Text;
            if (_btnDeployMod != null)
            {
                _btnDeployMod.Enabled = false;
                _btnDeployMod.Text = "Deploying...";
            }
            _lblSettingsModStatus.Text = "Preparing isolated OpenXRay x64 runtime and co-op scripts...";
            _lblSettingsModStatus.ForeColor = Theme.AccentHazard;

            System.Threading.ThreadPool.QueueUserWorkItem(_ =>
            {
                string error;
                string isoRoot;
                bool ok = ModDeployer.DeployIsolatedRuntime(targetPath, out isoRoot, out error);
                if (!IsDisposed)
                {
                    BeginInvoke((Action)(() =>
                    {
                        if (_btnDeployMod != null && !_btnDeployMod.IsDisposed)
                        {
                            _btnDeployMod.Enabled = true;
                            _btnDeployMod.Text = "Deploy runtime";
                        }
                        if (ok)
                        {
                            UpdateModStatus();
                            UpdateDiagnosticsTelemetry();
                            MessageBox.Show(
                                "Isolated Co-op engine & scripts prepared at:\n" + isoRoot +
                                "\n\nVanilla Clear Sky files remain completely untouched.",
                                "Deploy Success", MessageBoxButtons.OK, MessageBoxIcon.Information);
                        }
                        else
                        {
                            UpdateModStatus();
                            MessageBox.Show("Failed to prepare isolated Co-op runtime:\n\n" + error, "Deploy Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
                        }
                    }));
                }
            });
        }

        private void OpenGameFolder()
        {
            string p = ModDeployer.NormalizeGamePath(_tbGamePath.Text);
            if (!string.IsNullOrEmpty(p) && Directory.Exists(p))
            {
                Process.Start("explorer.exe", p);
            }
            else
            {
                MessageBox.Show("Invalid or non-existent game directory.", "Error", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private void OpenLogsFolder()
        {
            string runtime = ModDeployer.ResolveRuntimeRoot(_tbGamePath.Text);
            if (!string.IsNullOrEmpty(runtime) && Directory.Exists(runtime))
            {
                string appData = ModDeployer.ResolveEffectiveAppDataDir(runtime);
                string logs = Path.Combine(appData, "logs");
                if (!Directory.Exists(logs)) Directory.CreateDirectory(logs);
                Process.Start("explorer.exe", logs);
            }
            else
            {
                MessageBox.Show("No valid game or co-op runtime directory found yet. Set the game path first.",
                    "Logs Folder Unavailable", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private static string GetBaseDir()
        {
            string baseDir = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
            if (string.IsNullOrEmpty(baseDir) || !Directory.Exists(baseDir)) baseDir = AppDomain.CurrentDomain.BaseDirectory;
            return baseDir;
        }

        private void CollectDiagnostics()
        {
            string snapshotGamePath = _tbGamePath != null ? _tbGamePath.Text : "";
            string snapshotPlayer = _tbPlayerName != null ? _tbPlayerName.Text : "";
            string snapshotDirectIp = _tbDirectIp != null ? _tbDirectIp.Text : "";
            string snapshotDirectPort = _tbDirectPort != null ? _tbDirectPort.Text : "";
            string snapshotHostServer = _tbHostServerName != null ? _tbHostServerName.Text : "";
            string snapshotHostPlayer = _tbHostPlayerName != null ? _tbHostPlayerName.Text : "";
            string snapshotHostPort = _nudHostPort != null ? _nudHostPort.Value.ToString() : "";

            if (_btnGenerateDiag != null) _btnGenerateDiag.Enabled = false;
            _lblDiagStatus.Text = "Status: Collecting diagnostics (logs, dumps, saves)...";
            _lblDiagStatus.ForeColor = Theme.AccentHazard;

            System.Threading.ThreadPool.QueueUserWorkItem(_ =>
            {
                try
                {
                    string baseDir = GetBaseDir();
                    string diagDir = Path.Combine(baseDir, "diagnostics");
                    if (!Directory.Exists(diagDir)) Directory.CreateDirectory(diagDir);

                    string timestamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
                    string packName = "coop_diag_" + timestamp;
                    string packDir = Path.Combine(diagDir, packName);
                    if (Directory.Exists(packDir)) Directory.Delete(packDir, true);
                    Directory.CreateDirectory(packDir);

                    List<string> sysInfo = new List<string>();
                    sysInfo.Add("=================================================");
                    sysInfo.Add("  S.T.A.L.K.E.R. Clear Sky Co-op Diagnostic Pack");
                    sysInfo.Add("=================================================");
                    sysInfo.Add("Generated at: " + DateTime.UtcNow.ToString("o") + " (UTC)");
                    sysInfo.Add("OS Version: " + Environment.OSVersion.VersionString + (Environment.Is64BitOperatingSystem ? " (64-bit)" : " (32-bit)"));
                    sysInfo.Add("Machine Name: " + Environment.MachineName);
                    sysInfo.Add("User Name: " + Environment.UserName);
                    sysInfo.Add("Processor Count: " + Environment.ProcessorCount);
                    sysInfo.Add("CLR Version: " + Environment.Version);
                    sysInfo.Add("Launcher Executable: " + Assembly.GetExecutingAssembly().Location);
                    sysInfo.Add("Callsign: " + snapshotPlayer);
                    sysInfo.Add("Configured Game Path: " + snapshotGamePath);
                    sysInfo.Add("Direct Connect IP: " + snapshotDirectIp);
                    sysInfo.Add("Direct Connect Port: " + snapshotDirectPort);
                    sysInfo.Add("Host Server Name: " + snapshotHostServer);
                    sysInfo.Add("Host Player Name: " + snapshotHostPlayer);
                    sysInfo.Add("Host Port: " + snapshotHostPort);
                    sysInfo.Add("Local Adapter: " + NetworkHelper.GetActiveAdapterLabel());
                    File.WriteAllLines(Path.Combine(packDir, "system_info.txt"), sysInfo.ToArray());

                    string configPath = LauncherConfig.GetConfigPath();
                    if (File.Exists(configPath))
                    {
                        File.Copy(configPath, Path.Combine(packDir, "launcher_config.ini"), true);
                    }

                    List<string> candidateDirs = new List<string>();
                    string configuredGame = ModDeployer.NormalizeGamePath(snapshotGamePath);
                    if (!string.IsNullOrEmpty(configuredGame) && Directory.Exists(configuredGame))
                        candidateDirs.Add(configuredGame);
                    string isoRoot = ModDeployer.GetIsolatedRuntimeDir();
                    if (Directory.Exists(isoRoot) && !candidateDirs.Contains(isoRoot)) candidateDirs.Add(isoRoot);

                    string localHost = Path.Combine(baseDir, @"local\game-host");
                    if (Directory.Exists(localHost) && !candidateDirs.Contains(localHost)) candidateDirs.Add(localHost);
                    string localClient = Path.Combine(baseDir, @"local\game-client");
                    if (Directory.Exists(localClient) && !candidateDirs.Contains(localClient)) candidateDirs.Add(localClient);

                    string repoRoot = Path.GetFullPath(Path.Combine(baseDir, @"..\.."));
                    string repoHost = Path.Combine(repoRoot, @"local\game-host");
                    if (Directory.Exists(repoHost) && !candidateDirs.Contains(repoHost)) candidateDirs.Add(repoHost);
                    string repoClient = Path.Combine(repoRoot, @"local\game-client");
                    if (Directory.Exists(repoClient) && !candidateDirs.Contains(repoClient)) candidateDirs.Add(repoClient);

                    int collectedCount = 0;
                    foreach (string rootPath in candidateDirs)
                    {
                        string targetSub = Path.Combine(packDir, Path.GetFileName(rootPath.TrimEnd('\\', '/')));
                        if (!Directory.Exists(targetSub)) Directory.CreateDirectory(targetSub);

                        string fsgame = Path.Combine(rootPath, "fsgame.ltx");
                        if (File.Exists(fsgame))
                        {
                            File.Copy(fsgame, Path.Combine(targetSub, "fsgame.ltx"), true);
                        }

                        string appData = ModDeployer.ResolveEffectiveAppDataDir(rootPath);
                        if (Directory.Exists(appData))
                        {
                            string userLtx = Path.Combine(appData, "user.ltx");
                            if (File.Exists(userLtx)) File.Copy(userLtx, Path.Combine(targetSub, "user.ltx"), true);

                            string logsDir = Path.Combine(appData, "logs");
                            if (Directory.Exists(logsDir))
                            {
                                string destLogs = Path.Combine(targetSub, "logs");
                                Directory.CreateDirectory(destLogs);
                                var logFiles = new DirectoryInfo(logsDir).GetFiles("*.log");
                                Array.Sort(logFiles, (a, b) => b.LastWriteTimeUtc.CompareTo(a.LastWriteTimeUtc));
                                int count = Math.Min(logFiles.Length, 5);
                                for (int i = 0; i < count; i++)
                                {
                                    File.Copy(logFiles[i].FullName, Path.Combine(destLogs, logFiles[i].Name), true);
                                    collectedCount++;
                                }
                            }

                            string dumpsDir = Path.Combine(appData, "dumps");
                            if (Directory.Exists(dumpsDir))
                            {
                                string destDumps = Path.Combine(targetSub, "dumps");
                                Directory.CreateDirectory(destDumps);
                                var dumpFiles = new DirectoryInfo(dumpsDir).GetFiles("*.mdmp");
                                Array.Sort(dumpFiles, (a, b) => b.LastWriteTimeUtc.CompareTo(a.LastWriteTimeUtc));
                                int count = Math.Min(dumpFiles.Length, 3);
                                for (int i = 0; i < count; i++)
                                {
                                    File.Copy(dumpFiles[i].FullName, Path.Combine(destDumps, dumpFiles[i].Name), true);
                                    collectedCount++;
                                }
                            }

                            string savesDir = Path.Combine(appData, "savedgames");
                            if (Directory.Exists(savesDir))
                            {
                                string destSaves = Path.Combine(targetSub, "savedgames");
                                Directory.CreateDirectory(destSaves);
                                var saveFiles = new DirectoryInfo(savesDir).GetFiles("*.sav");
                                Array.Sort(saveFiles, (a, b) => b.LastWriteTimeUtc.CompareTo(a.LastWriteTimeUtc));
                                int count = Math.Min(saveFiles.Length, 2);
                                for (int i = 0; i < count; i++)
                                {
                                    File.Copy(saveFiles[i].FullName, Path.Combine(destSaves, saveFiles[i].Name), true);
                                    collectedCount++;
                                }
                            }
                        }
                    }

                    string scriptPath = Path.Combine(baseDir, @"scripts\collect_diagnostics.ps1");
                    if (!File.Exists(scriptPath)) scriptPath = Path.Combine(repoRoot, @"scripts\collect_diagnostics.ps1");
                    if (File.Exists(scriptPath))
                    {
                        try
                        {
                            ProcessStartInfo psi = new ProcessStartInfo
                            {
                                FileName = "powershell.exe",
                                Arguments = string.Format("-NoProfile -ExecutionPolicy Bypass -File \"{0}\" -OutDir \"{1}\"", scriptPath, packDir),
                                UseShellExecute = false,
                                CreateNoWindow = true
                            };
                            Process p = Process.Start(psi);
                            if (p != null) p.WaitForExit();
                        }
                        catch { }
                    }

                    string zipPath = Path.Combine(diagDir, packName + ".zip");
                    if (File.Exists(zipPath)) File.Delete(zipPath);
                    ZipFile.CreateFromDirectory(packDir, zipPath, CompressionLevel.Optimal, false);
                    try { Directory.Delete(packDir, true); } catch { }

                    if (!IsDisposed)
                    {
                        BeginInvoke((Action)(() =>
                        {
                            if (_btnGenerateDiag != null && !_btnGenerateDiag.IsDisposed) _btnGenerateDiag.Enabled = true;
                            _lblDiagStatus.Text = string.Format("Status: Diagnostic pack generated: {0}.zip ({1} files)", packName, collectedCount);
                            _lblDiagStatus.ForeColor = Theme.AccentSignal;
                            _btnOpenDiagFolder.Visible = true;
                        }));
                    }
                }
                catch (Exception ex)
                {
                    if (!IsDisposed)
                    {
                        BeginInvoke((Action)(() =>
                        {
                            if (_btnGenerateDiag != null && !_btnGenerateDiag.IsDisposed) _btnGenerateDiag.Enabled = true;
                            _lblDiagStatus.Text = "Status: Error collecting diagnostics: " + ex.Message;
                            _lblDiagStatus.ForeColor = Theme.AccentAlert;
                        }));
                    }
                }
            });
        }

        private void ScheduleAutoSave()
        {
            if (_saveDebounceTimer == null)
            {
                _saveDebounceTimer = new Timer { Interval = 500 };
                _saveDebounceTimer.Tick += (s, e) =>
                {
                    _saveDebounceTimer.Stop();
                    SaveConfig();
                };
            }
            _saveDebounceTimer.Stop();
            _saveDebounceTimer.Start();
        }

        private void SaveConfig()
        {
            try
            {
                if (_config == null) _config = new LauncherConfig();
                if (_tbPlayerName != null) _config.PlayerName = _tbPlayerName.Text.Trim();
                if (_tbGamePath != null) _config.GamePath = _tbGamePath.Text.Trim();
                if (_tbDirectIp != null) _config.DirectIp = _tbDirectIp.Text.Trim();
                if (_tbDirectPort != null) _config.DirectPort = _tbDirectPort.Text.Trim();
                if (_tbHostServerName != null) _config.HostServerName = _tbHostServerName.Text.Trim();
                if (_tbHostPlayerName != null) _config.HostPlayerName = _tbHostPlayerName.Text.Trim();
                if (_nudHostPort != null) _config.HostPort = _nudHostPort.Value;
                if (_cbHostBroadcast != null) _config.HostBroadcast = _cbHostBroadcast.Checked;
                if (_cbHostSkipIntro != null) _config.HostSkipIntro = _cbHostSkipIntro.Checked;
                if (_cbGlobalSkipIntro != null) _config.GlobalSkipIntro = _cbGlobalSkipIntro.Checked;
                _config.Save();
                _configDirty = false;
            }
            catch { }
        }

        private void ConfigureFirewall()
        {
            string launcherExe = Assembly.GetExecutingAssembly().Location;
            string runtimeRoot = ModDeployer.ResolveRuntimeRoot(_tbGamePath != null ? _tbGamePath.Text : "");
            string[] runtimeExes = (!string.IsNullOrEmpty(runtimeRoot) && Directory.Exists(runtimeRoot))
                ? new string[]
                {
                    Path.Combine(runtimeRoot, @"bin\x64\ClearSkyCoopGame.exe"),
                    Path.Combine(runtimeRoot, @"bin\x64\xrEngine.exe")
                }
                : new string[0];

            System.Threading.ThreadPool.QueueUserWorkItem(_ =>
            {
                try
                {
                    int hostPort = _nudHostPort != null ? _nudHostPort.Value : 27016;
                    int directPort = 27016;
                    if (_tbDirectPort != null) int.TryParse(_tbDirectPort.Text.Trim(), out directPort);
                    if (directPort < 1 || directPort > 65535) directPort = 27016;
                    SortedSet<int> udpPorts = new SortedSet<int> { 27015, hostPort, directPort };
                    string udpPortList = string.Join(",", udpPorts.Select(p => p.ToString()).ToArray());

                    List<string> cmds = new List<string>();
                    cmds.Add("netsh advfirewall firewall delete rule name=\"Clear Sky Coop UDP\"");
                    cmds.Add("netsh advfirewall firewall delete rule name=\"Clear Sky Coop ClearSkyCoopGame\"");
                    cmds.Add("netsh advfirewall firewall delete rule name=\"Clear Sky Coop xrEngine\"");
                    cmds.Add("netsh advfirewall firewall delete rule name=\"Clear Sky Coop Launcher\"");
                    cmds.Add(string.Format("netsh advfirewall firewall add rule name=\"Clear Sky Coop UDP\" dir=in action=allow protocol=UDP localport={0} profile=any", udpPortList));
                    cmds.Add(string.Format("netsh advfirewall firewall add rule name=\"Clear Sky Coop UDP\" dir=out action=allow protocol=UDP localport={0} profile=any", udpPortList));

                    if (File.Exists(launcherExe))
                    {
                        cmds.Add(string.Format("netsh advfirewall firewall add rule name=\"Clear Sky Coop Launcher\" dir=in action=allow program=\"{0}\" enable=yes profile=any", launcherExe));
                    }

                    foreach (string runtimeExe in runtimeExes)
                    {
                        if (File.Exists(runtimeExe))
                        {
                            string ruleName = "Clear Sky Coop " + Path.GetFileNameWithoutExtension(runtimeExe);
                            cmds.Add(string.Format("netsh advfirewall firewall add rule name=\"{0}\" dir=in action=allow program=\"{1}\" enable=yes profile=any", ruleName, runtimeExe));
                        }
                    }

                    string combinedArgs = "/c " + string.Join(" & ", cmds.ToArray());

                    ProcessStartInfo psi = new ProcessStartInfo
                    {
                        FileName = "cmd.exe",
                        Arguments = combinedArgs,
                        Verb = "runas",
                        UseShellExecute = true,
                        WindowStyle = ProcessWindowStyle.Hidden
                    };

                    Process p = Process.Start(psi);
                    if (p != null)
                    {
                        p.WaitForExit();
                        if (!IsDisposed)
                        {
                            BeginInvoke((Action)(() =>
                            {
                                MessageBox.Show("Windows Firewall rules configured successfully!\n\n" +
                                                "• UDP ports " + udpPortList + " allowed for Inbound and Outbound\n" +
                                                "• Clear Sky Co-op Launcher allowed for LAN beacon discovery\n" +
                                                string.Join("\n", runtimeExes.Where(File.Exists).Select(exe => "• " + Path.GetFileName(exe) + " allowed for co-op game traffic").ToArray()),
                                                "Windows Firewall Setup", MessageBoxButtons.OK, MessageBoxIcon.Information);
                            }));
                        }
                    }
                }
                catch (Exception ex)
                {
                    if (!IsDisposed)
                    {
                        BeginInvoke((Action)(() =>
                        {
                            MessageBox.Show("Could not configure firewall (requires Administrator elevation):\n" + ex.Message,
                                "Firewall Setup", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        }));
                    }
                }
            });
        }

        private static void EnableDoubleBuffer(Control c)
        {
            try
            {
                typeof(Control).InvokeMember("DoubleBuffered",
                    BindingFlags.SetProperty | BindingFlags.Instance | BindingFlags.NonPublic,
                    null, c, new object[] { true });
            }
            catch { }
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            SaveConfig();
            if (_procMonitorTimer != null)
            {
                _procMonitorTimer.Stop();
                _procMonitorTimer.Dispose();
                _procMonitorTimer = null;
            }
            if (_saveDebounceTimer != null)
            {
                _saveDebounceTimer.Stop();
                _saveDebounceTimer.Dispose();
                _saveDebounceTimer = null;
            }
            if (_modStatusTimer != null)
            {
                _modStatusTimer.Stop();
                _modStatusTimer.Dispose();
                _modStatusTimer = null;
            }
            foreach (Timer t in _ephemeralTimers)
            {
                t.Stop();
                t.Dispose();
            }
            _ephemeralTimers.Clear();
            if (_toolTip != null)
            {
                _toolTip.Dispose();
                _toolTip = null;
            }
            if (_beaconService != null)
            {
                _beaconService.Dispose();
            }
            base.OnFormClosing(e);
        }
    }
}