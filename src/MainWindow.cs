using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace BinItOrKeepIt
{
    internal sealed class MainWindow : Window
    {
        private enum AppScreen
        {
            Home,
            Sorting,
            Review,
            Complete
        }

        private const int ActionDebounceMs = 150;
        private const double MinZoomScale = 1.0;
        private const double MaxZoomScale = 6.0;
        private const double ZoomWheelFactor = 1.22;

        private readonly SessionStore _sessionStore = new SessionStore();
        private readonly PhotoLoader _photoLoader = new PhotoLoader();

        private AppScreen _currentScreen = AppScreen.Home;
        private FolderScanResult _scanResult;
        private readonly Dictionary<string, PhotoDecision> _decisions =
            new Dictionary<string, PhotoDecision>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, string> _moveDestinations =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _unreadableFiles =
            new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly Stack<UndoEntry> _undoStack = new Stack<UndoEntry>();

        private List<string> _savedMoveFolders = new List<string>();
        private string _currentCheckedFolder = null;
        private bool _isSidebarOpen = false;
        private bool _isCheckingUpdates = false;
        private bool _autoUpdatePromptShown = false;

        private int _currentIndex = 0;
        private int _loadGeneration = 0;
        private DateTime _lastActionUtc = DateTime.MinValue;
        private bool _isRecycling = false;
        private bool _bypassClosePrompt = false;

        // Scroll-wheel zoom & pan state
        private double _zoomScale = 1.0;
        private bool _isStageMouseDown = false;
        private Point _lastDragPoint;

        // Review async thumbnails
        private CancellationTokenSource _reviewThumbCts;
        private readonly List<string> _reviewDisplayPaths = new List<string>();
        private readonly Dictionary<string, ReviewCardRefs> _reviewCards =
            new Dictionary<string, ReviewCardRefs>(StringComparer.OrdinalIgnoreCase);

        // Root layers
        private Grid _rootGrid;
        private Grid _homeView;
        private Grid _sortingView;
        private Grid _reviewView;
        private Grid _completeView;
        private Border _busyOverlay;
        private TextBlock _busyTitleText;
        private TextBlock _busyDetailText;

        // Home controls
        private CheckBox _subfoldersCheck;
        private Border _folderSummaryBox;
        private TextBlock _folderNameText;
        private TextBlock _folderPathText;
        private TextBlock _folderCountText;
        private Border _resumeBanner;
        private TextBlock _resumeBannerText;
        private Button _startFreshButton;
        private Button _resumeButton;
        private Button _startSortingButton;
        private Button _checkUpdatesButton;
        private SavedSession _pendingSavedSession;

        // Sorting controls
        private Button _undoButton;
        private Border _statusBadge;
        private TextBlock _statusBadgeText;
        private TextBlock _progressText;
        private Button _sidebarToggleButton;
        private Button _finishReviewButton;
        private Border _progressBarFill;
        private Grid _progressBarTrack;
        private Grid _photoStage;
        private Border _folderSidebar;
        private StackPanel _folderListPanel;
        private TextBlock _folderEmptyHint;
        private readonly Dictionary<string, FolderRowRefs> _folderRowRefs =
            new Dictionary<string, FolderRowRefs>(StringComparer.OrdinalIgnoreCase);
        private Image _photoImage;
        private ScaleTransform _photoScale;
        private TranslateTransform _photoTranslate;
        private Border _previewBadgePill;
        private TextBlock _previewBadgeText;
        private Border _zoomHintPill;
        private TextBlock _zoomHintText;
        private Border _corruptCard;
        private TextBlock _corruptFileText;
        private TextBlock _corruptSizeText;
        private TextBlock _corruptTypeText;
        private TextBlock _corruptPathText;
        private TextBlock _loadingText;
        private TextBlock _dateCaptionText;
        private Button _binButton;
        private Button _keepButton;
        private Button _openFolderButton;

        // Review controls
        private TextBlock _reviewHeaderText;
        private TextBlock _reviewSubText;
        private ScrollViewer _reviewScroll;
        private Border _reviewMoveSection;
        private TextBlock _reviewMoveTitleText;
        private Button _reviewMoveToggleBtn;
        private StackPanel _reviewMoveListPanel;
        private bool _reviewMovePreviewsVisible = true;
        private readonly List<ReviewMoveGroupRefs> _reviewMoveGroupRefs = new List<ReviewMoveGroupRefs>();
        private TextBlock _reviewBinSectionHeader;
        private WrapPanel _reviewWrapPanel;
        private Border _reviewEmptyState;
        private Button _backToSortingButton;
        private Button _confirmRecycleButton;
        private Button _confirmMoveOnlyButton;
        private Button _confirmOrganiseButton;
        private Button _finishKeepAllButton;

        // Complete controls
        private TextBlock _completeTitleText;
        private TextBlock _completeBodyText;
        private Border _completeWarningBox;
        private TextBlock _completeWarningText;

        private sealed class FolderRowRefs
        {
            public Border RowBorder;
            public Border CheckBoxBorder;
            public UIElement CheckMark;
            public TextBlock NameText;
        }

        private sealed class ReviewMoveGroupRefs
        {
            public string DestinationFolder;
            public TextBlock SummaryText;
            public WrapPanel ThumbPanel;
            public List<string> PhotoPaths;
        }

        private sealed class ReviewCardRefs
        {
            public Border OuterCard;
            public Image Thumbnail;
            public Border PlaceholderBox;
            public Border StatusPill;
            public TextBlock StatusPillText;
            public Border UnreadablePill;
            public Border KeptOverlay;
            public bool IsMoveCard;
            public string OriginalMoveFolder;
        }

        public MainWindow()
        {
            Title = "BinIt or KeepIt";
            FontFamily = UiTheme.PrimaryFont;
            Background = UiTheme.BgCanvas;
            Foreground = UiTheme.TextPrimary;
            Width = 1280;
            Height = 800;
            MinWidth = 960;
            MinHeight = 640;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            WindowState = WindowState.Maximized;

            UiTheme.ApplyGlobalDarkStyles(Resources);

            ImageSource appIcon = UiTheme.LoadEmbeddedAppIcon();
            if (appIcon != null)
            {
                Icon = appIcon;
            }

            _savedMoveFolders = _sessionStore.GetMoveFolders();

            BuildLayout(appIcon);
            RebuildFolderSidebarList();
            SwitchScreen(AppScreen.Home);

            SourceInitialized += (s, e) => NativeShell.EnableDarkTitleBar(this);
            Loaded += (s, e) => RunUpdateCheck(false);
            PreviewKeyDown += OnWindowPreviewKeyDown;
            Closing += OnWindowClosing;
        }

        private void BuildLayout(ImageSource appIcon)
        {
            _rootGrid = new Grid();
            _rootGrid.Background = UiTheme.BgCanvas;

            _homeView = BuildHomeView(appIcon);
            _sortingView = BuildSortingView();
            _reviewView = BuildReviewView();
            _completeView = BuildCompleteView();
            _busyOverlay = BuildBusyOverlay();

            _rootGrid.Children.Add(_homeView);
            _rootGrid.Children.Add(_sortingView);
            _rootGrid.Children.Add(_reviewView);
            _rootGrid.Children.Add(_completeView);
            _rootGrid.Children.Add(_busyOverlay);

            Content = _rootGrid;
        }

        #region Home View

        private Grid BuildHomeView(ImageSource appIcon)
        {
            Grid host = new Grid();
            host.Background = UiTheme.BgCanvas;

            ScrollViewer scroller = new ScrollViewer();
            scroller.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            scroller.HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
            scroller.Background = UiTheme.BgCanvas;

            Border card = new Border();
            card.Background = UiTheme.SurfaceCard;
            card.BorderBrush = UiTheme.BorderSubtle;
            card.BorderThickness = new Thickness(1);
            card.CornerRadius = new CornerRadius(16);
            card.Padding = new Thickness(46, 42, 46, 42);
            card.Margin = new Thickness(24, 32, 24, 32);
            card.MaxWidth = 650;
            card.MinWidth = 480;
            card.HorizontalAlignment = HorizontalAlignment.Center;
            card.VerticalAlignment = VerticalAlignment.Center;
            card.Effect = UiTheme.CreateCardShadow();

            StackPanel stack = new StackPanel();
            stack.HorizontalAlignment = HorizontalAlignment.Stretch;

            if (appIcon != null)
            {
                Image logo = new Image();
                logo.Source = appIcon;
                logo.Width = 72;
                logo.Height = 72;
                logo.HorizontalAlignment = HorizontalAlignment.Center;
                logo.Margin = new Thickness(0, 0, 0, 14);
                RenderOptions.SetBitmapScalingMode(logo, BitmapScalingMode.HighQuality);
                stack.Children.Add(logo);
            }

            TextBlock title = new TextBlock();
            title.Text = "BinIt or KeepIt";
            title.FontSize = 34;
            title.FontWeight = FontWeights.Bold;
            title.Foreground = UiTheme.TextPrimary;
            title.HorizontalAlignment = HorizontalAlignment.Center;
            title.Margin = new Thickness(0, 0, 0, 8);
            stack.Children.Add(title);

            TextBlock subtitle = new TextBlock();
            subtitle.Text = "Sort through your photos one by one.\nNothing is moved until you review at the end.";
            subtitle.FontSize = 16.5;
            subtitle.Foreground = UiTheme.TextSecondary;
            subtitle.TextAlignment = TextAlignment.Center;
            subtitle.LineHeight = 24;
            subtitle.Margin = new Thickness(0, 0, 0, 30);
            stack.Children.Add(subtitle);

            Button chooseBtn = UiTheme.CreateStyledButton(
                "Choose a Photo Folder",
                UiTheme.CreateFolderIcon(Brushes.White, 24),
                UiTheme.NeutralBlue,
                UiTheme.NeutralBlueHover,
                UiTheme.NeutralBluePressed,
                Brushes.White,
                null,
                20,
                FontWeights.SemiBold,
                14,
                new Thickness(32, 16, 32, 16));
            chooseBtn.HorizontalAlignment = HorizontalAlignment.Center;
            chooseBtn.MinWidth = 320;
            chooseBtn.Click += OnChooseFolderClicked;
            stack.Children.Add(chooseBtn);

            _subfoldersCheck = new CheckBox();
            _subfoldersCheck.Content = "Also include photos inside subfolders";
            _subfoldersCheck.FontSize = 16;
            _subfoldersCheck.Foreground = UiTheme.TextSecondary;
            _subfoldersCheck.HorizontalAlignment = HorizontalAlignment.Center;
            _subfoldersCheck.VerticalContentAlignment = VerticalAlignment.Center;
            _subfoldersCheck.Margin = new Thickness(0, 20, 0, 0);
            _subfoldersCheck.Checked += OnIncludeSubfoldersChanged;
            _subfoldersCheck.Unchecked += OnIncludeSubfoldersChanged;
            stack.Children.Add(_subfoldersCheck);

            _folderSummaryBox = new Border();
            _folderSummaryBox.Background = UiTheme.SurfaceInset;
            _folderSummaryBox.BorderBrush = UiTheme.BorderSubtle;
            _folderSummaryBox.BorderThickness = new Thickness(1);
            _folderSummaryBox.CornerRadius = new CornerRadius(14);
            _folderSummaryBox.Padding = new Thickness(24, 20, 24, 22);
            _folderSummaryBox.Margin = new Thickness(0, 28, 0, 0);
            _folderSummaryBox.Visibility = Visibility.Collapsed;

            StackPanel summaryStack = new StackPanel();

            _folderNameText = new TextBlock();
            _folderNameText.FontSize = 20;
            _folderNameText.FontWeight = FontWeights.SemiBold;
            _folderNameText.Foreground = UiTheme.TextPrimary;
            _folderNameText.TextTrimming = TextTrimming.CharacterEllipsis;
            _folderNameText.HorizontalAlignment = HorizontalAlignment.Center;
            summaryStack.Children.Add(_folderNameText);

            _folderPathText = new TextBlock();
            _folderPathText.FontSize = 13.5;
            _folderPathText.Foreground = UiTheme.TextMuted;
            _folderPathText.TextTrimming = TextTrimming.CharacterEllipsis;
            _folderPathText.HorizontalAlignment = HorizontalAlignment.Center;
            _folderPathText.Margin = new Thickness(0, 3, 0, 12);
            summaryStack.Children.Add(_folderPathText);

            _folderCountText = new TextBlock();
            _folderCountText.FontSize = 17;
            _folderCountText.FontWeight = FontWeights.Medium;
            _folderCountText.Foreground = UiTheme.TextPrimary;
            _folderCountText.TextWrapping = TextWrapping.Wrap;
            _folderCountText.TextAlignment = TextAlignment.Center;
            _folderCountText.Margin = new Thickness(0, 0, 0, 18);
            summaryStack.Children.Add(_folderCountText);

            _resumeBanner = new Border();
            _resumeBanner.Background = UiTheme.AccentBlueBg;
            _resumeBanner.BorderBrush = UiTheme.AccentBlueBorder;
            _resumeBanner.BorderThickness = new Thickness(1);
            _resumeBanner.CornerRadius = new CornerRadius(12);
            _resumeBanner.Padding = new Thickness(18, 16, 18, 16);
            _resumeBanner.Margin = new Thickness(0, 0, 0, 4);
            _resumeBanner.Visibility = Visibility.Collapsed;

            StackPanel resumeStack = new StackPanel();
            _resumeBannerText = new TextBlock();
            _resumeBannerText.FontSize = 16.5;
            _resumeBannerText.FontWeight = FontWeights.SemiBold;
            _resumeBannerText.Foreground = UiTheme.TextPrimary;
            _resumeBannerText.TextAlignment = TextAlignment.Center;
            _resumeBannerText.TextWrapping = TextWrapping.Wrap;
            _resumeBannerText.Margin = new Thickness(0, 0, 0, 14);
            resumeStack.Children.Add(_resumeBannerText);

            _resumeButton = UiTheme.CreateStyledButton(
                "Resume Sorting",
                UiTheme.CreatePlayArrowIcon(Brushes.White, 22),
                UiTheme.KeepGreen,
                UiTheme.KeepGreenHover,
                UiTheme.KeepGreenPressed,
                Brushes.White,
                null,
                19.5,
                FontWeights.SemiBold,
                12,
                new Thickness(26, 14, 26, 14));
            _resumeButton.HorizontalAlignment = HorizontalAlignment.Stretch;
            _resumeButton.Margin = new Thickness(0, 0, 0, 10);
            _resumeButton.Click += OnResumeSortingClicked;
            resumeStack.Children.Add(_resumeButton);

            _startFreshButton = UiTheme.CreateStyledButton(
                "Start Over from Photo 1",
                null,
                UiTheme.SurfaceElevated,
                UiTheme.SurfaceHover,
                UiTheme.SurfacePressed,
                UiTheme.TextPrimary,
                UiTheme.BorderStrong,
                16,
                FontWeights.Medium,
                12,
                new Thickness(20, 10, 20, 10));
            _startFreshButton.HorizontalAlignment = HorizontalAlignment.Stretch;
            _startFreshButton.Click += OnStartFreshClicked;
            resumeStack.Children.Add(_startFreshButton);

            _resumeBanner.Child = resumeStack;
            summaryStack.Children.Add(_resumeBanner);

            _startSortingButton = UiTheme.CreateStyledButton(
                "Start Sorting",
                UiTheme.CreatePlayArrowIcon(Brushes.White, 22),
                UiTheme.KeepGreen,
                UiTheme.KeepGreenHover,
                UiTheme.KeepGreenPressed,
                Brushes.White,
                null,
                21,
                FontWeights.SemiBold,
                14,
                new Thickness(32, 16, 32, 16));
            _startSortingButton.HorizontalAlignment = HorizontalAlignment.Stretch;
            _startSortingButton.Click += OnStartFreshClicked;
            summaryStack.Children.Add(_startSortingButton);

            _folderSummaryBox.Child = summaryStack;
            stack.Children.Add(_folderSummaryBox);

            card.Child = stack;
            scroller.Content = card;
            host.Children.Add(scroller);

            // Quiet bottom-right version label + Check for Updates link
            StackPanel versionBar = new StackPanel();
            versionBar.Orientation = Orientation.Horizontal;
            versionBar.HorizontalAlignment = HorizontalAlignment.Right;
            versionBar.VerticalAlignment = VerticalAlignment.Bottom;
            versionBar.Margin = new Thickness(0, 0, 22, 14);

            TextBlock versionLabel = new TextBlock();
            versionLabel.Text = "v" + UpdateChecker.AppVersion;
            versionLabel.FontSize = 13.5;
            versionLabel.Foreground = UiTheme.TextMuted;
            versionLabel.VerticalAlignment = VerticalAlignment.Center;
            versionBar.Children.Add(versionLabel);

            TextBlock dotSep = new TextBlock();
            dotSep.Text = "  •  ";
            dotSep.FontSize = 13.5;
            dotSep.Foreground = UiTheme.TextMuted;
            dotSep.VerticalAlignment = VerticalAlignment.Center;
            versionBar.Children.Add(dotSep);

            _checkUpdatesButton = UiTheme.CreateStyledButton(
                "Check for Updates",
                UiTheme.CreateUpdateCheckIcon(UiTheme.TextSecondary, 14),
                Brushes.Transparent,
                UiTheme.SurfaceElevated,
                UiTheme.SurfaceHover,
                UiTheme.TextSecondary,
                null,
                13.5,
                FontWeights.Medium,
                8,
                new Thickness(10, 6, 10, 6));
            _checkUpdatesButton.VerticalAlignment = VerticalAlignment.Center;
            _checkUpdatesButton.Click += OnCheckForUpdatesClicked;
            versionBar.Children.Add(_checkUpdatesButton);

            host.Children.Add(versionBar);
            return host;
        }

        private void OnCheckForUpdatesClicked(object sender, RoutedEventArgs e)
        {
            RunUpdateCheck(true);
        }

        private void RunUpdateCheck(bool isManual)
        {
            if (_isCheckingUpdates) return;
            _isCheckingUpdates = true;

            if (isManual && _checkUpdatesButton != null)
            {
                _checkUpdatesButton.IsEnabled = false;
                UiTheme.SetButtonLabel(_checkUpdatesButton, "Checking...");
            }

            Task.Run(() => UpdateChecker.CheckForUpdates()).ContinueWith(t =>
            {
                UpdateCheckResult result = (t.IsFaulted || t.IsCanceled || t.Result == null)
                    ? new UpdateCheckResult { Status = UpdateCheckStatus.Failed }
                    : t.Result;

                Dispatcher.BeginInvoke(new Action(() =>
                {
                    _isCheckingUpdates = false;

                    if (_checkUpdatesButton != null)
                    {
                        _checkUpdatesButton.IsEnabled = true;
                        UiTheme.SetButtonLabel(_checkUpdatesButton, "Check for Updates");
                    }

                    if (!IsLoaded) return;

                    if (result.Status == UpdateCheckStatus.UpdateAvailable)
                    {
                        if (isManual || (!_autoUpdatePromptShown && _currentScreen == AppScreen.Home))
                        {
                            _autoUpdatePromptShown = true;
                            UpdateDialog.ShowUpdateAvailable(this, result.LatestVersion, result.DownloadUrl);
                        }
                    }
                    else if (isManual)
                    {
                        if (result.Status == UpdateCheckStatus.UpToDate)
                        {
                            UpdateDialog.ShowInfo(this, "Up to Date", "You're already using the latest version!");
                        }
                        else
                        {
                            UpdateDialog.ShowInfo(
                                this,
                                "Check for Updates",
                                "Could not check for updates right now. Please check your internet connection.");
                        }
                    }
                }));
            });
        }

        private void OnChooseFolderClicked(object sender, RoutedEventArgs e)
        {
            string picked = NativeShell.PickFolder(this, _sessionStore.LastFolderPath);
            if (string.IsNullOrEmpty(picked)) return;

            _sessionStore.LastFolderPath = picked;
            ScanAndDisplayFolder(picked);
        }

        private void OnIncludeSubfoldersChanged(object sender, RoutedEventArgs e)
        {
            if (_scanResult != null && !string.IsNullOrEmpty(_scanResult.FolderPath))
            {
                ScanAndDisplayFolder(_scanResult.FolderPath);
            }
        }

        private void ScanAndDisplayFolder(string folderPath)
        {
            bool includeSub = _subfoldersCheck.IsChecked == true;
            _scanResult = PhotoLoader.ScanFolder(folderPath, includeSub);

            _folderSummaryBox.Visibility = Visibility.Visible;
            _folderNameText.Text = _scanResult.FolderName;
            _folderPathText.Text = _scanResult.FolderPath;

            int photoCount = _scanResult.PhotoPaths.Count;
            int videoCount = _scanResult.VideoCount;

            if (photoCount == 0)
            {
                if (videoCount > 0)
                {
                    _folderCountText.Text = string.Format(
                        "No photos found here ({0} left untouched).",
                        UiTheme.Plural(videoCount, "video", "videos"));
                }
                else
                {
                    _folderCountText.Text = "No photos found in this folder.";
                }

                _resumeBanner.Visibility = Visibility.Collapsed;
                _startSortingButton.Visibility = Visibility.Collapsed;
                _pendingSavedSession = null;
                return;
            }

            if (videoCount > 0)
            {
                _folderCountText.Text = string.Format(
                    "{0} found ({1} left untouched)",
                    UiTheme.Plural(photoCount, "photo", "photos"),
                    UiTheme.Plural(videoCount, "video", "videos"));
            }
            else
            {
                _folderCountText.Text = string.Format(
                    "{0} found",
                    UiTheme.Plural(photoCount, "photo", "photos"));
            }

            SavedSession saved = _sessionStore.FindSession(folderPath, includeSub);
            _pendingSavedSession = null;

            if (saved != null)
            {
                Dictionary<string, PhotoDecision> validRestored = _sessionStore.RestoreDecisions(saved, folderPath, _scanResult.PhotoPaths);
                if (validRestored.Count > 0)
                {
                    _pendingSavedSession = saved;
                    int resumePhotoNum = Math.Max(1, Math.Min(photoCount, saved.CurrentIndex + 1));
                    _resumeBannerText.Text = string.Format(
                        "Resume where you left off (Photo {0} of {1})?",
                        resumePhotoNum,
                        photoCount);
                    _resumeBanner.Visibility = Visibility.Visible;
                    _startSortingButton.Visibility = Visibility.Collapsed;
                    return;
                }
            }

            _resumeBanner.Visibility = Visibility.Collapsed;
            _startSortingButton.Visibility = Visibility.Visible;
        }

        private void OnStartFreshClicked(object sender, RoutedEventArgs e)
        {
            if (_scanResult == null || _scanResult.PhotoPaths.Count == 0) return;

            _sessionStore.ClearSession(_scanResult.FolderPath, _scanResult.IncludeSubfolders);
            _decisions.Clear();
            _moveDestinations.Clear();
            _unreadableFiles.Clear();
            _undoStack.Clear();
            _currentCheckedFolder = null;
            _photoLoader.ClearCache();
            _currentIndex = 0;
            SwitchScreen(AppScreen.Sorting);
            LoadCurrentPhoto();
        }

        private void OnResumeSortingClicked(object sender, RoutedEventArgs e)
        {
            if (_scanResult == null || _scanResult.PhotoPaths.Count == 0) return;

            _decisions.Clear();
            _moveDestinations.Clear();
            _unreadableFiles.Clear();
            _undoStack.Clear();
            _currentCheckedFolder = null;
            _photoLoader.ClearCache();

            if (_pendingSavedSession != null)
            {
                Dictionary<string, PhotoDecision> restored = _sessionStore.RestoreDecisions(
                    _pendingSavedSession,
                    _scanResult.FolderPath,
                    _scanResult.PhotoPaths);
                foreach (KeyValuePair<string, PhotoDecision> kv in restored)
                {
                    _decisions[kv.Key] = kv.Value;
                }

                Dictionary<string, string> restoredMoves = _sessionStore.RestoreMoveDestinations(
                    _pendingSavedSession,
                    _scanResult.FolderPath,
                    _scanResult.PhotoPaths);
                foreach (KeyValuePair<string, string> kv in restoredMoves)
                {
                    _moveDestinations[kv.Key] = kv.Value;
                }

                int idx = _pendingSavedSession.CurrentIndex;
                if (idx < 0) idx = 0;
                if (idx >= _scanResult.PhotoPaths.Count) idx = _scanResult.PhotoPaths.Count - 1;
                _currentIndex = idx;
            }
            else
            {
                _currentIndex = 0;
            }

            SwitchScreen(AppScreen.Sorting);
            LoadCurrentPhoto();
        }

        #endregion

        #region Sorting View

        private Grid BuildSortingView()
        {
            Grid host = new Grid();
            host.Background = UiTheme.BgCanvas;
            host.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // Top bar
            host.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) }); // Photo stage + optional right sidebar
            host.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // Bottom action bar

            // TOP BAR
            Border topBarBorder = new Border();
            topBarBorder.Background = UiTheme.SurfaceChrome;
            topBarBorder.BorderBrush = UiTheme.BorderSubtle;
            topBarBorder.BorderThickness = new Thickness(0, 0, 0, 1);

            StackPanel topBarWrapper = new StackPanel();

            Grid topBar = new Grid();
            topBar.Margin = new Thickness(24, 13, 24, 13);
            topBar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            topBar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            topBar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            // Left: Undo button + current status pill
            StackPanel leftGroup = new StackPanel();
            leftGroup.Orientation = Orientation.Horizontal;
            leftGroup.VerticalAlignment = VerticalAlignment.Center;
            leftGroup.HorizontalAlignment = HorizontalAlignment.Left;

            _undoButton = UiTheme.CreateStyledButton(
                "Go Back / Undo",
                UiTheme.CreateUndoIcon(UiTheme.TextPrimary, 18),
                UiTheme.SurfaceElevated,
                UiTheme.SurfaceHover,
                UiTheme.SurfacePressed,
                UiTheme.TextPrimary,
                UiTheme.BorderStrong,
                16,
                FontWeights.Medium,
                10,
                new Thickness(16, 9, 18, 9));
            _undoButton.Click += OnUndoClicked;
            leftGroup.Children.Add(_undoButton);

            _statusBadge = new Border();
            _statusBadge.CornerRadius = new CornerRadius(10);
            _statusBadge.Padding = new Thickness(12, 6, 12, 6);
            _statusBadge.Margin = new Thickness(12, 0, 0, 0);
            _statusBadge.VerticalAlignment = VerticalAlignment.Center;
            _statusBadge.Visibility = Visibility.Collapsed;

            _statusBadgeText = new TextBlock();
            _statusBadgeText.FontSize = 14.5;
            _statusBadgeText.FontWeight = FontWeights.SemiBold;
            _statusBadge.Child = _statusBadgeText;
            leftGroup.Children.Add(_statusBadge);

            Grid.SetColumn(leftGroup, 0);
            topBar.Children.Add(leftGroup);

            // Center: Progress counter
            _progressText = new TextBlock();
            _progressText.FontSize = 18.5;
            _progressText.FontWeight = FontWeights.SemiBold;
            _progressText.Foreground = UiTheme.TextPrimary;
            _progressText.VerticalAlignment = VerticalAlignment.Center;
            _progressText.HorizontalAlignment = HorizontalAlignment.Center;
            Grid.SetColumn(_progressText, 1);
            topBar.Children.Add(_progressText);

            // Right: Sort into Folders toggle + Finish & Review button
            StackPanel rightGroup = new StackPanel();
            rightGroup.Orientation = Orientation.Horizontal;
            rightGroup.HorizontalAlignment = HorizontalAlignment.Right;
            rightGroup.VerticalAlignment = VerticalAlignment.Center;

            _sidebarToggleButton = UiTheme.CreateStyledButton(
                "Sort into Folders",
                UiTheme.CreateFolderMoveIcon(UiTheme.TextPrimary, 18),
                UiTheme.SurfaceElevated,
                UiTheme.SurfaceHover,
                UiTheme.SurfacePressed,
                UiTheme.TextPrimary,
                UiTheme.BorderStrong,
                16,
                FontWeights.Medium,
                10,
                new Thickness(16, 9, 16, 9));
            _sidebarToggleButton.Margin = new Thickness(0, 0, 10, 0);
            _sidebarToggleButton.Click += OnToggleSidebarClicked;
            rightGroup.Children.Add(_sidebarToggleButton);

            _finishReviewButton = UiTheme.CreateStyledButton(
                "Finish & Review",
                UiTheme.CreateReviewIcon(UiTheme.TextPrimary, 18),
                UiTheme.SurfaceElevated,
                UiTheme.SurfaceHover,
                UiTheme.SurfacePressed,
                UiTheme.TextPrimary,
                UiTheme.BorderStrong,
                16,
                FontWeights.Medium,
                10,
                new Thickness(18, 9, 18, 9));
            _finishReviewButton.Click += OnFinishAndReviewClicked;
            rightGroup.Children.Add(_finishReviewButton);

            Grid.SetColumn(rightGroup, 2);
            topBar.Children.Add(rightGroup);

            topBarWrapper.Children.Add(topBar);

            // Progress bar
            _progressBarTrack = new Grid();
            _progressBarTrack.Height = 3;
            _progressBarTrack.Background = UiTheme.BorderSubtle;
            _progressBarFill = new Border();
            _progressBarFill.Background = UiTheme.NeutralBlue;
            _progressBarFill.HorizontalAlignment = HorizontalAlignment.Left;
            _progressBarFill.Width = 0;
            _progressBarTrack.Children.Add(_progressBarFill);
            _progressBarTrack.SizeChanged += (s, e) => UpdateProgressBarWidth();
            topBarWrapper.Children.Add(_progressBarTrack);

            topBarBorder.Child = topBarWrapper;
            Grid.SetRow(topBarBorder, 0);
            host.Children.Add(topBarBorder);

            // CENTER PHOTO STAGE
            _photoStage = new Grid();
            _photoStage.Background = UiTheme.BgCanvas;
            _photoStage.ClipToBounds = true;
            _photoStage.Margin = new Thickness(24, 18, 24, 6);
            _photoStage.PreviewMouseWheel += OnPhotoStageMouseWheel;
            _photoStage.MouseLeftButtonDown += OnPhotoStageMouseDown;
            _photoStage.MouseMove += OnPhotoStageMouseMove;
            _photoStage.MouseLeftButtonUp += OnPhotoStageMouseUp;
            _photoStage.SizeChanged += (s, e) =>
            {
                if (_zoomScale > MinZoomScale)
                {
                    ClampPanOffset();
                }
            };

            _photoScale = new ScaleTransform(1.0, 1.0);
            _photoTranslate = new TranslateTransform(0.0, 0.0);
            TransformGroup tg = new TransformGroup();
            tg.Children.Add(_photoScale);
            tg.Children.Add(_photoTranslate);

            _photoImage = new Image();
            _photoImage.Stretch = Stretch.Uniform;
            _photoImage.HorizontalAlignment = HorizontalAlignment.Center;
            _photoImage.VerticalAlignment = VerticalAlignment.Center;
            _photoImage.RenderTransformOrigin = new Point(0.5, 0.5);
            _photoImage.RenderTransform = tg;
            _photoImage.Cursor = Cursors.Arrow;
            RenderOptions.SetBitmapScalingMode(_photoImage, BitmapScalingMode.HighQuality);
            _photoStage.Children.Add(_photoImage);

            _loadingText = new TextBlock();
            _loadingText.Text = "Loading photo...";
            _loadingText.FontSize = 18;
            _loadingText.Foreground = UiTheme.TextSecondary;
            _loadingText.HorizontalAlignment = HorizontalAlignment.Center;
            _loadingText.VerticalAlignment = VerticalAlignment.Center;
            _loadingText.Visibility = Visibility.Collapsed;
            _photoStage.Children.Add(_loadingText);

            // Enhanced actionable dark error card (only shown when all fallbacks fail)
            _corruptCard = BuildErrorCard();
            _photoStage.Children.Add(_corruptCard);

            // Fallback preview badge (top-left, e.g. "MPO Preview (Frame 1)" or "Low-res preview (file may be damaged)")
            _previewBadgePill = new Border();
            _previewBadgePill.Background = UiTheme.AccentAmberBg;
            _previewBadgePill.BorderBrush = UiTheme.AccentAmberBorder;
            _previewBadgePill.BorderThickness = new Thickness(1);
            _previewBadgePill.CornerRadius = new CornerRadius(14);
            _previewBadgePill.Padding = new Thickness(13, 6, 13, 6);
            _previewBadgePill.HorizontalAlignment = HorizontalAlignment.Left;
            _previewBadgePill.VerticalAlignment = VerticalAlignment.Top;
            _previewBadgePill.Margin = new Thickness(12);
            _previewBadgePill.IsHitTestVisible = false;
            _previewBadgePill.Visibility = Visibility.Collapsed;

            _previewBadgeText = new TextBlock();
            _previewBadgeText.FontSize = 13.5;
            _previewBadgeText.FontWeight = FontWeights.SemiBold;
            _previewBadgeText.Foreground = UiTheme.AccentAmberText;
            _previewBadgePill.Child = _previewBadgeText;
            _photoStage.Children.Add(_previewBadgePill);

            // Live zoom pill (top-right, visible only when zoomed > 1.0x)
            _zoomHintPill = new Border();
            _zoomHintPill.Background = UiTheme.FloatingPillBg;
            _zoomHintPill.BorderBrush = UiTheme.BorderStrong;
            _zoomHintPill.BorderThickness = new Thickness(1);
            _zoomHintPill.CornerRadius = new CornerRadius(16);
            _zoomHintPill.Padding = new Thickness(14, 7, 14, 7);
            _zoomHintPill.HorizontalAlignment = HorizontalAlignment.Right;
            _zoomHintPill.VerticalAlignment = VerticalAlignment.Top;
            _zoomHintPill.Margin = new Thickness(12);
            _zoomHintPill.IsHitTestVisible = false;
            _zoomHintPill.Visibility = Visibility.Collapsed;

            _zoomHintText = new TextBlock();
            _zoomHintText.FontSize = 13.5;
            _zoomHintText.Foreground = UiTheme.TextPrimary;
            _zoomHintPill.Child = _zoomHintText;
            _photoStage.Children.Add(_zoomHintPill);

            // MIDDLE AREA: Left = Photo Stage + Date Caption, Right = Collapsible Move-to-Folder Sidebar
            Grid middleArea = new Grid();
            middleArea.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            middleArea.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            Grid photoColumn = new Grid();
            photoColumn.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            photoColumn.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            Grid.SetRow(_photoStage, 0);
            photoColumn.Children.Add(_photoStage);

            // DATE TAKEN CAPTION
            _dateCaptionText = new TextBlock();
            _dateCaptionText.FontSize = 16;
            _dateCaptionText.Foreground = UiTheme.TextSecondary;
            _dateCaptionText.HorizontalAlignment = HorizontalAlignment.Center;
            _dateCaptionText.Margin = new Thickness(16, 4, 16, 10);
            Grid.SetRow(_dateCaptionText, 1);
            photoColumn.Children.Add(_dateCaptionText);

            Grid.SetColumn(photoColumn, 0);
            middleArea.Children.Add(photoColumn);

            _folderSidebar = BuildFolderSidebar();
            Grid.SetColumn(_folderSidebar, 1);
            middleArea.Children.Add(_folderSidebar);

            Grid.SetRow(middleArea, 1);
            host.Children.Add(middleArea);

            // BOTTOM ACTION BAR (3-column layout: spacer | centered Bin/Keep | bottom-right Open Folder)
            Border bottomBar = new Border();
            bottomBar.Background = UiTheme.SurfaceChrome;
            bottomBar.BorderBrush = UiTheme.BorderSubtle;
            bottomBar.BorderThickness = new Thickness(0, 1, 0, 0);
            bottomBar.Padding = new Thickness(24, 16, 24, 13);

            StackPanel bottomStack = new StackPanel();

            Grid actionRow = new Grid();
            actionRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            actionRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            actionRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            StackPanel btnRow = new StackPanel();
            btnRow.Orientation = Orientation.Horizontal;
            btnRow.HorizontalAlignment = HorizontalAlignment.Center;

            _binButton = UiTheme.CreateStyledButton(
                "Bin It",
                UiTheme.CreateTrashIcon(Brushes.White, 26),
                UiTheme.BinRed,
                UiTheme.BinRedHover,
                UiTheme.BinRedPressed,
                Brushes.White,
                null,
                22,
                FontWeights.Bold,
                14,
                new Thickness(44, 15, 44, 15));
            _binButton.MinWidth = 246;
            _binButton.Margin = new Thickness(0, 0, 28, 0);
            _binButton.Click += (s, e) => RecordDecisionAndAdvance(PhotoDecision.Bin);
            btnRow.Children.Add(_binButton);

            _keepButton = UiTheme.CreateStyledButton(
                "Keep It",
                UiTheme.CreateCheckIcon(Brushes.White, 26),
                UiTheme.KeepGreen,
                UiTheme.KeepGreenHover,
                UiTheme.KeepGreenPressed,
                Brushes.White,
                null,
                22,
                FontWeights.Bold,
                14,
                new Thickness(44, 15, 44, 15));
            _keepButton.MinWidth = 246;
            _keepButton.Click += (s, e) => RecordDecisionAndAdvance(PhotoDecision.Keep);
            btnRow.Children.Add(_keepButton);

            Grid.SetColumn(btnRow, 1);
            actionRow.Children.Add(btnRow);

            // Secondary subtle "Open Folder" button anchored bottom-right
            _openFolderButton = UiTheme.CreateStyledButton(
                "Open Folder",
                UiTheme.CreateFolderIcon(UiTheme.TextSecondary, 16),
                UiTheme.SurfaceChrome,
                UiTheme.SurfaceElevated,
                UiTheme.SurfaceHover,
                UiTheme.TextSecondary,
                UiTheme.BorderStrong,
                14.5,
                FontWeights.Medium,
                10,
                new Thickness(14, 9, 15, 9));
            _openFolderButton.HorizontalAlignment = HorizontalAlignment.Right;
            _openFolderButton.VerticalAlignment = VerticalAlignment.Center;
            _openFolderButton.Click += OnOpenCurrentFolderClicked;
            Grid.SetColumn(_openFolderButton, 2);
            actionRow.Children.Add(_openFolderButton);

            bottomStack.Children.Add(actionRow);

            TextBlock shortcuts = new TextBlock();
            shortcuts.Text = "Shortcuts: Left / Right = Prev / Next  •  D = Bin It  •  K = Keep It  •  Z or Backspace = Undo  •  Scroll = Zoom  •  Double-click = Reset";
            shortcuts.FontSize = 13.5;
            shortcuts.Foreground = UiTheme.TextMuted;
            shortcuts.HorizontalAlignment = HorizontalAlignment.Center;
            shortcuts.TextAlignment = TextAlignment.Center;
            shortcuts.TextWrapping = TextWrapping.Wrap;
            shortcuts.Margin = new Thickness(0, 11, 0, 0);
            bottomStack.Children.Add(shortcuts);

            bottomBar.Child = bottomStack;
            Grid.SetRow(bottomBar, 2);
            host.Children.Add(bottomBar);

            return host;
        }

        private Border BuildFolderSidebar()
        {
            Border sidebar = new Border();
            sidebar.Width = 294;
            sidebar.Background = UiTheme.SurfaceCard;
            sidebar.BorderBrush = UiTheme.BorderSubtle;
            sidebar.BorderThickness = new Thickness(1, 0, 0, 0);
            sidebar.Visibility = Visibility.Collapsed;

            Grid layout = new Grid();
            layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // Header
            layout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) }); // Folder list
            layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // Footer buttons

            // Sidebar Header
            Border headerBox = new Border();
            headerBox.BorderBrush = UiTheme.BorderSubtle;
            headerBox.BorderThickness = new Thickness(0, 0, 0, 1);
            headerBox.Padding = new Thickness(16, 14, 12, 13);

            StackPanel headerStack = new StackPanel();

            Grid titleRow = new Grid();
            titleRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            titleRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            TextBlock heading = new TextBlock();
            heading.Text = "Move Kept Photo To:";
            heading.FontSize = 16.5;
            heading.FontWeight = FontWeights.SemiBold;
            heading.Foreground = UiTheme.TextPrimary;
            heading.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(heading, 0);
            titleRow.Children.Add(heading);

            Button hideBtn = UiTheme.CreateStyledButton(
                string.Empty,
                UiTheme.CreateCloseIcon(UiTheme.TextSecondary, 14),
                Brushes.Transparent,
                UiTheme.SurfaceElevated,
                UiTheme.SurfaceHover,
                UiTheme.TextSecondary,
                null,
                13,
                FontWeights.Normal,
                6,
                new Thickness(6));
            hideBtn.Width = 28;
            hideBtn.Height = 28;
            hideBtn.ToolTip = "Hide sidebar";
            hideBtn.Click += (s, e) => SetSidebarOpen(false);
            // Center the icon cleanly inside the compact close button
            StackPanel hideSp = hideBtn.Content as StackPanel;
            if (hideSp != null && hideSp.Children.Count > 0)
            {
                FrameworkElement iconFe = hideSp.Children[0] as FrameworkElement;
                if (iconFe != null) iconFe.Margin = new Thickness(0);
                if (hideSp.Children.Count > 1) hideSp.Children.RemoveAt(1);
            }
            Grid.SetColumn(hideBtn, 1);
            titleRow.Children.Add(hideBtn);

            headerStack.Children.Add(titleRow);

            TextBlock helper = new TextBlock();
            helper.Text = "Optional — leave unticked to keep it where it is.";
            helper.FontSize = 13.5;
            helper.Foreground = UiTheme.TextSecondary;
            helper.TextWrapping = TextWrapping.Wrap;
            helper.Margin = new Thickness(0, 5, 4, 0);
            headerStack.Children.Add(helper);

            headerBox.Child = headerStack;
            Grid.SetRow(headerBox, 0);
            layout.Children.Add(headerBox);

            // Scrollable Folder List
            ScrollViewer scroller = new ScrollViewer();
            scroller.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            scroller.HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
            scroller.Padding = new Thickness(12, 12, 12, 12);

            StackPanel listContainer = new StackPanel();

            _folderEmptyHint = new TextBlock();
            _folderEmptyHint.Text = "No folders added yet.\n\nClick \"+ Add Folder\" below to choose folders where you'd like to move kept photos.";
            _folderEmptyHint.FontSize = 14.5;
            _folderEmptyHint.Foreground = UiTheme.TextMuted;
            _folderEmptyHint.TextWrapping = TextWrapping.Wrap;
            _folderEmptyHint.LineHeight = 21;
            _folderEmptyHint.Margin = new Thickness(4, 8, 4, 8);
            listContainer.Children.Add(_folderEmptyHint);

            _folderListPanel = new StackPanel();
            listContainer.Children.Add(_folderListPanel);

            scroller.Content = listContainer;
            Grid.SetRow(scroller, 1);
            layout.Children.Add(scroller);

            // Footer: + Add Folder
            Border footerBox = new Border();
            footerBox.BorderBrush = UiTheme.BorderSubtle;
            footerBox.BorderThickness = new Thickness(0, 1, 0, 0);
            footerBox.Padding = new Thickness(12, 12, 12, 14);

            Button addFolderBtn = UiTheme.CreateStyledButton(
                "+ Add Folder",
                null,
                UiTheme.SurfaceElevated,
                UiTheme.SurfaceHover,
                UiTheme.SurfacePressed,
                UiTheme.TextPrimary,
                UiTheme.BorderStrong,
                15.5,
                FontWeights.SemiBold,
                10,
                new Thickness(14, 10, 14, 10));
            addFolderBtn.HorizontalAlignment = HorizontalAlignment.Stretch;
            addFolderBtn.ToolTip = "Pick an existing folder or create a new one";
            addFolderBtn.Click += OnAddDestinationFolderClicked;
            footerBox.Child = addFolderBtn;

            Grid.SetRow(footerBox, 2);
            layout.Children.Add(footerBox);

            sidebar.Child = layout;
            return sidebar;
        }

        private void OnToggleSidebarClicked(object sender, RoutedEventArgs e)
        {
            SetSidebarOpen(!_isSidebarOpen);
        }

        private void SetSidebarOpen(bool open)
        {
            _isSidebarOpen = open;
            if (_folderSidebar != null)
            {
                _folderSidebar.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
            }
            if (_sidebarToggleButton != null)
            {
                _sidebarToggleButton.Background = open ? UiTheme.AccentBlueBg : UiTheme.SurfaceElevated;
                _sidebarToggleButton.BorderBrush = open ? UiTheme.NeutralBlue : UiTheme.BorderStrong;
            }
        }

        private void OnAddDestinationFolderClicked(object sender, RoutedEventArgs e)
        {
            string startDir = _savedMoveFolders.Count > 0
                ? _savedMoveFolders[_savedMoveFolders.Count - 1]
                : (_scanResult != null ? _scanResult.FolderPath : _sessionStore.LastFolderPath);

            string picked = NativeShell.PickFolder(this, startDir, "Choose a Destination Folder", true);
            if (string.IsNullOrEmpty(picked)) return;

            _sessionStore.AddMoveFolder(picked);
            _savedMoveFolders = _sessionStore.GetMoveFolders();
            RebuildFolderSidebarList();
        }

        private void OnRemoveDestinationFolderClicked(string folderPath)
        {
            _sessionStore.RemoveMoveFolder(folderPath);
            _savedMoveFolders = _sessionStore.GetMoveFolders();

            string normRemoved = folderPath.TrimEnd('\\', '/');
            if (!string.IsNullOrEmpty(_currentCheckedFolder)
                && string.Equals(_currentCheckedFolder.TrimEnd('\\', '/'), normRemoved, StringComparison.OrdinalIgnoreCase))
            {
                _currentCheckedFolder = null;
            }

            // Clear any queued move assignments pointing to the removed folder (photos stay safely in place)
            List<string> toClear = new List<string>();
            foreach (KeyValuePair<string, string> kv in _moveDestinations)
            {
                if (!string.IsNullOrEmpty(kv.Value)
                    && string.Equals(kv.Value.TrimEnd('\\', '/'), normRemoved, StringComparison.OrdinalIgnoreCase))
                {
                    toClear.Add(kv.Key);
                }
            }
            for (int i = 0; i < toClear.Count; i++)
            {
                _moveDestinations.Remove(toClear[i]);
            }

            RebuildFolderSidebarList();
            if (_currentScreen == AppScreen.Sorting)
            {
                UpdateSortingHeader();
            }
        }

        private void RebuildFolderSidebarList()
        {
            if (_folderListPanel == null) return;

            _folderListPanel.Children.Clear();
            _folderRowRefs.Clear();

            if (_savedMoveFolders == null || _savedMoveFolders.Count == 0)
            {
                if (_folderEmptyHint != null) _folderEmptyHint.Visibility = Visibility.Visible;
                return;
            }

            if (_folderEmptyHint != null) _folderEmptyHint.Visibility = Visibility.Collapsed;

            // Count leaf folder names so duplicate names show their parent folder for clarity
            Dictionary<string, int> nameCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < _savedMoveFolders.Count; i++)
            {
                string leaf = GetFolderDisplayName(_savedMoveFolders[i]);
                int c;
                nameCounts.TryGetValue(leaf, out c);
                nameCounts[leaf] = c + 1;
            }

            for (int i = 0; i < _savedMoveFolders.Count; i++)
            {
                string folderPath = _savedMoveFolders[i];
                string leafName = GetFolderDisplayName(folderPath);
                bool showParentHint = nameCounts.ContainsKey(leafName) && nameCounts[leafName] > 1;
                Border row = CreateFolderSidebarRow(folderPath, leafName, showParentHint);
                _folderListPanel.Children.Add(row);
            }

            RefreshFolderSidebarSelection();
        }

        private Border CreateFolderSidebarRow(string folderPath, string displayName, bool showParentHint)
        {
            Border rowBorder = new Border();
            rowBorder.Background = UiTheme.SurfaceInset;
            rowBorder.BorderBrush = UiTheme.BorderSubtle;
            rowBorder.BorderThickness = new Thickness(1.25);
            rowBorder.CornerRadius = new CornerRadius(10);
            rowBorder.Padding = new Thickness(10, 9, 6, 9);
            rowBorder.Margin = new Thickness(0, 0, 0, 8);
            rowBorder.Cursor = Cursors.Hand;
            rowBorder.ToolTip = folderPath;

            Grid rowGrid = new Grid();
            rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); // Large checkbox box
            rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) }); // Name
            rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); // Remove x

            // Large checkbox visual (22x22)
            Border checkBoxBorder = new Border();
            checkBoxBorder.Width = 22;
            checkBoxBorder.Height = 22;
            checkBoxBorder.CornerRadius = new CornerRadius(5);
            checkBoxBorder.Background = UiTheme.SurfaceElevated;
            checkBoxBorder.BorderBrush = UiTheme.BorderStrong;
            checkBoxBorder.BorderThickness = new Thickness(1.5);
            checkBoxBorder.Margin = new Thickness(0, 0, 11, 0);
            checkBoxBorder.VerticalAlignment = VerticalAlignment.Center;

            UIElement checkMark = UiTheme.CreateCheckIcon(Brushes.White, 14);
            checkMark.Visibility = Visibility.Collapsed;
            checkBoxBorder.Child = checkMark;

            Grid.SetColumn(checkBoxBorder, 0);
            rowGrid.Children.Add(checkBoxBorder);

            StackPanel nameStack = new StackPanel();
            nameStack.VerticalAlignment = VerticalAlignment.Center;

            TextBlock nameText = new TextBlock();
            nameText.Text = displayName;
            nameText.FontSize = 16;
            nameText.FontWeight = FontWeights.Medium;
            nameText.Foreground = UiTheme.TextPrimary;
            nameText.TextTrimming = TextTrimming.CharacterEllipsis;
            nameStack.Children.Add(nameText);

            if (showParentHint)
            {
                string parent = Path.GetDirectoryName(folderPath.TrimEnd('\\', '/'));
                string parentName = GetFolderDisplayName(parent);
                if (!string.IsNullOrEmpty(parentName))
                {
                    TextBlock hintText = new TextBlock();
                    hintText.Text = "in " + parentName;
                    hintText.FontSize = 12;
                    hintText.Foreground = UiTheme.TextMuted;
                    hintText.TextTrimming = TextTrimming.CharacterEllipsis;
                    nameStack.Children.Add(hintText);
                }
            }

            Grid.SetColumn(nameStack, 1);
            rowGrid.Children.Add(nameStack);

            Button removeBtn = UiTheme.CreateStyledButton(
                string.Empty,
                UiTheme.CreateCloseIcon(UiTheme.TextMuted, 13),
                Brushes.Transparent,
                UiTheme.SurfaceHover,
                UiTheme.SurfacePressed,
                UiTheme.TextMuted,
                null,
                12,
                FontWeights.Normal,
                6,
                new Thickness(5));
            removeBtn.Width = 26;
            removeBtn.Height = 26;
            removeBtn.Margin = new Thickness(4, 0, 0, 0);
            removeBtn.VerticalAlignment = VerticalAlignment.Center;
            removeBtn.ToolTip = "Remove from list (does not delete the folder on your computer)";
            StackPanel remSp = removeBtn.Content as StackPanel;
            if (remSp != null && remSp.Children.Count > 0)
            {
                FrameworkElement remFe = remSp.Children[0] as FrameworkElement;
                if (remFe != null) remFe.Margin = new Thickness(0);
                if (remSp.Children.Count > 1) remSp.Children.RemoveAt(1);
            }
            string capturedPath = folderPath;
            removeBtn.Click += (s, e) =>
            {
                e.Handled = true;
                OnRemoveDestinationFolderClicked(capturedPath);
            };
            Grid.SetColumn(removeBtn, 2);
            rowGrid.Children.Add(removeBtn);

            rowBorder.Child = rowGrid;

            FolderRowRefs refs = new FolderRowRefs();
            refs.RowBorder = rowBorder;
            refs.CheckBoxBorder = checkBoxBorder;
            refs.CheckMark = checkMark;
            refs.NameText = nameText;
            _folderRowRefs[folderPath] = refs;

            rowBorder.MouseLeftButtonUp += (s, e) =>
            {
                ToggleFolderSelection(capturedPath);
            };
            rowBorder.MouseEnter += (s, e) =>
            {
                bool isSelected = !string.IsNullOrEmpty(_currentCheckedFolder)
                    && string.Equals(_currentCheckedFolder, capturedPath, StringComparison.OrdinalIgnoreCase);
                if (!isSelected)
                {
                    rowBorder.Background = UiTheme.SurfaceElevated;
                }
            };
            rowBorder.MouseLeave += (s, e) =>
            {
                bool isSelected = !string.IsNullOrEmpty(_currentCheckedFolder)
                    && string.Equals(_currentCheckedFolder, capturedPath, StringComparison.OrdinalIgnoreCase);
                rowBorder.Background = isSelected ? UiTheme.AccentBlueBg : UiTheme.SurfaceInset;
            };

            return rowBorder;
        }

        private void ToggleFolderSelection(string folderPath)
        {
            if (_currentScreen != AppScreen.Sorting) return;

            bool wasSelected = !string.IsNullOrEmpty(_currentCheckedFolder)
                && string.Equals(_currentCheckedFolder, folderPath, StringComparison.OrdinalIgnoreCase);

            _currentCheckedFolder = wasSelected ? null : folderPath;

            // If this photo is already marked Keep (e.g., after stepping back), keep its saved destination in sync
            string currentPath = GetCurrentPhotoPath();
            if (!string.IsNullOrEmpty(currentPath))
            {
                PhotoDecision d;
                if (_decisions.TryGetValue(currentPath, out d) && d == PhotoDecision.Keep)
                {
                    if (!string.IsNullOrEmpty(_currentCheckedFolder))
                    {
                        _moveDestinations[currentPath] = _currentCheckedFolder;
                    }
                    else
                    {
                        _moveDestinations.Remove(currentPath);
                    }
                    UpdateSortingHeader();
                }
            }

            RefreshFolderSidebarSelection();
        }

        private void RefreshFolderSidebarSelection()
        {
            foreach (KeyValuePair<string, FolderRowRefs> kv in _folderRowRefs)
            {
                bool isSelected = !string.IsNullOrEmpty(_currentCheckedFolder)
                    && string.Equals(_currentCheckedFolder, kv.Key, StringComparison.OrdinalIgnoreCase);

                FolderRowRefs refs = kv.Value;
                refs.RowBorder.Background = isSelected ? UiTheme.AccentBlueBg : UiTheme.SurfaceInset;
                refs.RowBorder.BorderBrush = isSelected ? UiTheme.NeutralBlue : UiTheme.BorderSubtle;
                refs.CheckBoxBorder.Background = isSelected ? UiTheme.NeutralBlue : UiTheme.SurfaceElevated;
                refs.CheckBoxBorder.BorderBrush = isSelected ? UiTheme.NeutralBlue : UiTheme.BorderStrong;
                refs.CheckMark.Visibility = isSelected ? Visibility.Visible : Visibility.Collapsed;
                refs.NameText.FontWeight = isSelected ? FontWeights.SemiBold : FontWeights.Medium;
            }
        }

        private static string GetFolderDisplayName(string folderPath)
        {
            if (string.IsNullOrEmpty(folderPath)) return string.Empty;
            string trimmed = folderPath.TrimEnd('\\', '/');
            string leaf = Path.GetFileName(trimmed);
            return string.IsNullOrEmpty(leaf) ? trimmed : leaf;
        }

        private Border BuildErrorCard()
        {
            Border card = new Border();
            card.Background = UiTheme.SurfaceCard;
            card.BorderBrush = UiTheme.BorderStrong;
            card.BorderThickness = new Thickness(1);
            card.CornerRadius = new CornerRadius(16);
            card.Padding = new Thickness(34, 28, 34, 28);
            card.HorizontalAlignment = HorizontalAlignment.Center;
            card.VerticalAlignment = VerticalAlignment.Center;
            card.MaxWidth = 600;
            card.MinWidth = 440;
            card.Effect = UiTheme.CreateCardShadow();
            card.Visibility = Visibility.Collapsed;

            StackPanel stack = new StackPanel();
            stack.HorizontalAlignment = HorizontalAlignment.Stretch;

            UIElement brokenIcon = UiTheme.CreateBrokenPhotoIcon(UiTheme.AccentAmberText, 48);
            FrameworkElement brokenFe = brokenIcon as FrameworkElement;
            if (brokenFe != null)
            {
                brokenFe.Margin = new Thickness(0, 0, 0, 12);
                brokenFe.HorizontalAlignment = HorizontalAlignment.Center;
            }
            stack.Children.Add(brokenIcon);

            _corruptFileText = new TextBlock();
            _corruptFileText.FontSize = 19;
            _corruptFileText.FontWeight = FontWeights.SemiBold;
            _corruptFileText.Foreground = UiTheme.TextPrimary;
            _corruptFileText.TextAlignment = TextAlignment.Center;
            _corruptFileText.TextWrapping = TextWrapping.Wrap;
            _corruptFileText.Margin = new Thickness(0, 0, 0, 16);
            stack.Children.Add(_corruptFileText);

            // File details inset box
            Border detailsBox = new Border();
            detailsBox.Background = UiTheme.SurfaceInset;
            detailsBox.BorderBrush = UiTheme.BorderSubtle;
            detailsBox.BorderThickness = new Thickness(1);
            detailsBox.CornerRadius = new CornerRadius(10);
            detailsBox.Padding = new Thickness(16, 13, 16, 13);
            detailsBox.Margin = new Thickness(0, 0, 0, 18);

            Grid detailsGrid = new Grid();
            detailsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(122) });
            detailsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            detailsGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            detailsGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            detailsGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            _corruptSizeText = AddDetailRow(detailsGrid, 0, "File size:");
            _corruptTypeText = AddDetailRow(detailsGrid, 1, "Detected type:");
            _corruptPathText = AddDetailRow(detailsGrid, 2, "Location:");

            detailsBox.Child = detailsGrid;
            stack.Children.Add(detailsBox);

            // Actionable buttons: Open in System Viewer + Reveal in Folder
            StackPanel actionBtns = new StackPanel();
            actionBtns.Orientation = Orientation.Horizontal;
            actionBtns.HorizontalAlignment = HorizontalAlignment.Center;
            actionBtns.Margin = new Thickness(0, 0, 0, 16);

            Button openSystemBtn = UiTheme.CreateStyledButton(
                "Open in System Viewer",
                UiTheme.CreateExternalLinkIcon(UiTheme.TextPrimary, 17),
                UiTheme.NeutralBlue,
                UiTheme.NeutralBlueHover,
                UiTheme.NeutralBluePressed,
                Brushes.White,
                null,
                15.5,
                FontWeights.SemiBold,
                10,
                new Thickness(18, 10, 20, 10));
            openSystemBtn.Margin = new Thickness(0, 0, 12, 0);
            openSystemBtn.Click += OnOpenCurrentInSystemViewerClicked;
            actionBtns.Children.Add(openSystemBtn);

            Button revealBtn = UiTheme.CreateStyledButton(
                "Reveal in Folder",
                UiTheme.CreateFolderIcon(UiTheme.TextPrimary, 17),
                UiTheme.SurfaceElevated,
                UiTheme.SurfaceHover,
                UiTheme.SurfacePressed,
                UiTheme.TextPrimary,
                UiTheme.BorderStrong,
                15.5,
                FontWeights.Medium,
                10,
                new Thickness(18, 10, 20, 10));
            revealBtn.Click += OnOpenCurrentFolderClicked;
            actionBtns.Children.Add(revealBtn);

            stack.Children.Add(actionBtns);

            TextBlock sub = new TextBlock();
            sub.Text = "You can still choose to keep it safe or bin it using the buttons below.";
            sub.FontSize = 14.5;
            sub.Foreground = UiTheme.TextSecondary;
            sub.TextAlignment = TextAlignment.Center;
            sub.TextWrapping = TextWrapping.Wrap;
            stack.Children.Add(sub);

            card.Child = stack;
            return card;
        }

        private static TextBlock AddDetailRow(Grid grid, int rowIndex, string label)
        {
            TextBlock lbl = new TextBlock();
            lbl.Text = label;
            lbl.FontSize = 14;
            lbl.FontWeight = FontWeights.SemiBold;
            lbl.Foreground = UiTheme.TextMuted;
            lbl.Margin = new Thickness(0, rowIndex == 0 ? 0 : 6, 10, 0);
            Grid.SetRow(lbl, rowIndex);
            Grid.SetColumn(lbl, 0);
            grid.Children.Add(lbl);

            TextBlock val = new TextBlock();
            val.FontSize = 14;
            val.Foreground = UiTheme.TextPrimary;
            val.TextWrapping = TextWrapping.Wrap;
            val.Margin = new Thickness(0, rowIndex == 0 ? 0 : 6, 0, 0);
            Grid.SetRow(val, rowIndex);
            Grid.SetColumn(val, 1);
            grid.Children.Add(val);

            return val;
        }

        private string GetCurrentPhotoPath()
        {
            if (_scanResult == null || _currentIndex < 0 || _currentIndex >= _scanResult.PhotoPaths.Count)
            {
                return null;
            }
            return _scanResult.PhotoPaths[_currentIndex];
        }

        private void OnOpenCurrentFolderClicked(object sender, RoutedEventArgs e)
        {
            string path = GetCurrentPhotoPath();
            if (!string.IsNullOrEmpty(path))
            {
                NativeShell.RevealInExplorer(path);
            }
        }

        private void OnOpenCurrentInSystemViewerClicked(object sender, RoutedEventArgs e)
        {
            string path = GetCurrentPhotoPath();
            if (!string.IsNullOrEmpty(path))
            {
                NativeShell.OpenInSystemViewer(path);
            }
        }

        private void LoadCurrentPhoto()
        {
            if (_scanResult == null || _scanResult.PhotoPaths.Count == 0) return;
            if (_currentIndex < 0) _currentIndex = 0;
            if (_currentIndex >= _scanResult.PhotoPaths.Count)
            {
                OpenReviewScreen();
                return;
            }

            ResetZoom();

            string currentPhotoPath = _scanResult.PhotoPaths[_currentIndex];
            string savedDest;
            PhotoDecision currentDec;
            if (_decisions.TryGetValue(currentPhotoPath, out currentDec)
                && currentDec == PhotoDecision.Keep
                && _moveDestinations.TryGetValue(currentPhotoPath, out savedDest)
                && !string.IsNullOrEmpty(savedDest))
            {
                _currentCheckedFolder = savedDest;
            }
            else
            {
                _currentCheckedFolder = null;
            }

            RefreshFolderSidebarSelection();
            UpdateSortingHeader();

            int gen = ++_loadGeneration;
            string path = currentPhotoPath;

            // Update Open Folder tooltip with current full path
            _openFolderButton.ToolTip = string.Format("Show in Windows Explorer (O)\n{0}", path);

            Task<LoadedPhoto> loadTask = _photoLoader.GetPhotoAsync(path);
            _photoLoader.PreloadAround(_scanResult.PhotoPaths, _currentIndex);

            if (loadTask.IsCompleted)
            {
                ApplyLoadedPhoto(gen, path, loadTask.Result);
                return;
            }

            Task.Delay(120).ContinueWith(_ =>
            {
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (gen != _loadGeneration || loadTask.IsCompleted) return;
                    _photoImage.Source = null;
                    _corruptCard.Visibility = Visibility.Collapsed;
                    _previewBadgePill.Visibility = Visibility.Collapsed;
                    _loadingText.Visibility = Visibility.Visible;
                    _dateCaptionText.Text = string.Empty;
                }));
            });

            loadTask.ContinueWith(t =>
            {
                LoadedPhoto loaded;
                if (t.IsFaulted || t.IsCanceled)
                {
                    loaded = new LoadedPhoto();
                    loaded.FilePath = path;
                    loaded.IsCorrupted = true;
                    loaded.DateCaption = string.Empty;
                }
                else
                {
                    loaded = t.Result;
                }

                Dispatcher.BeginInvoke(new Action(() =>
                {
                    ApplyLoadedPhoto(gen, path, loaded);
                }));
            });
        }

        private void ApplyLoadedPhoto(int gen, string path, LoadedPhoto loaded)
        {
            if (gen != _loadGeneration) return;

            _loadingText.Visibility = Visibility.Collapsed;

            if (loaded == null || loaded.IsCorrupted || loaded.Image == null)
            {
                _unreadableFiles.Add(path);
                _photoImage.Source = null;
                _photoImage.Visibility = Visibility.Collapsed;
                _previewBadgePill.Visibility = Visibility.Collapsed;

                _corruptFileText.Text = string.Format("Could not display this file: {0}", Path.GetFileName(path));
                long sizeBytes = loaded != null ? loaded.FileSizeBytes : 0;
                string detectedType = (loaded != null && !string.IsNullOrEmpty(loaded.DetectedType))
                    ? loaded.DetectedType
                    : "Unknown format";

                _corruptSizeText.Text = PhotoLoader.FormatFileSize(sizeBytes);
                _corruptTypeText.Text = detectedType;
                _corruptPathText.Text = path;

                _corruptCard.Visibility = Visibility.Visible;
                _dateCaptionText.Text = (loaded != null && loaded.DateCaption != null) ? loaded.DateCaption : string.Empty;
            }
            else
            {
                _unreadableFiles.Remove(path);
                _corruptCard.Visibility = Visibility.Collapsed;
                _photoImage.Visibility = Visibility.Visible;
                _photoImage.Source = loaded.Image;
                _dateCaptionText.Text = loaded.DateCaption ?? string.Empty;

                if (!string.IsNullOrEmpty(loaded.PreviewBadge))
                {
                    _previewBadgeText.Text = loaded.PreviewBadge;
                    _previewBadgePill.Visibility = Visibility.Visible;
                }
                else
                {
                    _previewBadgePill.Visibility = Visibility.Collapsed;
                }
            }
        }

        private void UpdateSortingHeader()
        {
            int total = _scanResult != null ? _scanResult.PhotoPaths.Count : 0;
            _progressText.Text = string.Format("Photo {0} of {1}", _currentIndex + 1, total);
            _undoButton.IsEnabled = _undoStack.Count > 0 || _currentIndex > 0;

            int binCount = CountByDecision(PhotoDecision.Bin);
            int moveCount = CountQueuedMoves();
            int pendingTotal = binCount + moveCount;
            UiTheme.SetButtonLabel(
                _finishReviewButton,
                pendingTotal > 0 ? string.Format("Finish & Review ({0})", pendingTotal) : "Finish & Review");

            PhotoDecision currentDecision = PhotoDecision.Undecided;
            string currentPath = null;
            if (_scanResult != null && _currentIndex >= 0 && _currentIndex < total)
            {
                currentPath = _scanResult.PhotoPaths[_currentIndex];
                _decisions.TryGetValue(currentPath, out currentDecision);
            }

            if (currentDecision == PhotoDecision.Keep)
            {
                string moveDest;
                if (currentPath != null && _moveDestinations.TryGetValue(currentPath, out moveDest) && !string.IsNullOrEmpty(moveDest))
                {
                    _statusBadge.Background = UiTheme.AccentBlueBg;
                    _statusBadgeText.Foreground = UiTheme.AccentBlueText;
                    _statusBadgeText.Text = string.Format("Currently: Move to {0}", GetFolderDisplayName(moveDest));
                }
                else
                {
                    _statusBadge.Background = UiTheme.KeptPillBg;
                    _statusBadgeText.Foreground = UiTheme.KeptPillText;
                    _statusBadgeText.Text = "Currently: Kept";
                }
                _statusBadge.Visibility = Visibility.Visible;
            }
            else if (currentDecision == PhotoDecision.Bin)
            {
                _statusBadge.Background = UiTheme.BinPillBg;
                _statusBadgeText.Foreground = UiTheme.BinPillText;
                _statusBadgeText.Text = "Currently: Marked to Delete";
                _statusBadge.Visibility = Visibility.Visible;
            }
            else
            {
                _statusBadge.Visibility = Visibility.Collapsed;
            }

            UpdateProgressBarWidth();
        }

        private void UpdateProgressBarWidth()
        {
            if (_progressBarTrack == null || _progressBarFill == null || _scanResult == null || _scanResult.PhotoPaths.Count == 0)
            {
                return;
            }

            double trackWidth = _progressBarTrack.ActualWidth;
            if (trackWidth <= 0) return;

            double ratio = (double)(_currentIndex + 1) / _scanResult.PhotoPaths.Count;
            if (ratio > 1.0) ratio = 1.0;
            _progressBarFill.Width = trackWidth * ratio;
        }

        private bool CanTriggerAction()
        {
            DateTime now = DateTime.UtcNow;
            if ((now - _lastActionUtc).TotalMilliseconds < ActionDebounceMs)
            {
                return false;
            }
            _lastActionUtc = now;
            return true;
        }

        private void RecordDecisionAndAdvance(PhotoDecision decision)
        {
            if (_currentScreen != AppScreen.Sorting || _scanResult == null || _scanResult.PhotoPaths.Count == 0) return;
            if (!CanTriggerAction()) return;

            string currentPath = _scanResult.PhotoPaths[_currentIndex];
            PhotoDecision prevDecision;
            _decisions.TryGetValue(currentPath, out prevDecision);
            string prevMoveFolder;
            _moveDestinations.TryGetValue(currentPath, out prevMoveFolder);

            UndoEntry entry = new UndoEntry();
            entry.Index = _currentIndex;
            entry.FilePath = currentPath;
            entry.PreviousDecision = prevDecision;
            entry.PreviousMoveFolder = prevMoveFolder;
            _undoStack.Push(entry);

            _decisions[currentPath] = decision;

            if (decision == PhotoDecision.Keep && !string.IsNullOrEmpty(_currentCheckedFolder))
            {
                _moveDestinations[currentPath] = _currentCheckedFolder;
            }
            else
            {
                _moveDestinations.Remove(currentPath);
            }

            _currentCheckedFolder = null;

            if (_currentIndex + 1 < _scanResult.PhotoPaths.Count)
            {
                _currentIndex++;
                LoadCurrentPhoto();
            }
            else
            {
                OpenReviewScreen();
            }
        }

        private void NavigatePreviousPhoto()
        {
            if (_currentScreen != AppScreen.Sorting || _currentIndex <= 0) return;
            _currentIndex--;
            LoadCurrentPhoto();
        }

        private void NavigateNextPhoto()
        {
            if (_currentScreen != AppScreen.Sorting || _scanResult == null) return;
            if (_currentIndex + 1 >= _scanResult.PhotoPaths.Count) return;
            _currentIndex++;
            LoadCurrentPhoto();
        }

        private void OnUndoClicked(object sender, RoutedEventArgs e)
        {
            PerformUndo();
        }

        private void PerformUndo()
        {
            if (_currentScreen != AppScreen.Sorting) return;
            if (!CanTriggerAction()) return;

            if (_undoStack.Count > 0)
            {
                UndoEntry last = _undoStack.Pop();
                if (last.PreviousDecision == PhotoDecision.Undecided)
                {
                    _decisions.Remove(last.FilePath);
                }
                else
                {
                    _decisions[last.FilePath] = last.PreviousDecision;
                }

                if (last.PreviousDecision == PhotoDecision.Keep && !string.IsNullOrEmpty(last.PreviousMoveFolder))
                {
                    _moveDestinations[last.FilePath] = last.PreviousMoveFolder;
                }
                else
                {
                    _moveDestinations.Remove(last.FilePath);
                }

                if (_scanResult != null && last.Index >= 0 && last.Index < _scanResult.PhotoPaths.Count)
                {
                    _currentIndex = last.Index;
                }
                LoadCurrentPhoto();
                return;
            }

            // Fallback when undo stack is empty (e.g. immediately after resuming a saved session)
            if (_currentIndex > 0)
            {
                _currentIndex--;
                LoadCurrentPhoto();
            }
        }

        private void OnFinishAndReviewClicked(object sender, RoutedEventArgs e)
        {
            OpenReviewScreen();
        }

        #region Scroll-Wheel Zoom & Drag-Pan

        private void ResetZoom()
        {
            _zoomScale = MinZoomScale;
            _isStageMouseDown = false;

            if (_photoScale != null)
            {
                _photoScale.ScaleX = 1.0;
                _photoScale.ScaleY = 1.0;
            }
            if (_photoTranslate != null)
            {
                _photoTranslate.X = 0.0;
                _photoTranslate.Y = 0.0;
            }
            if (_photoImage != null)
            {
                _photoImage.Cursor = Cursors.Arrow;
            }
            if (_zoomHintPill != null)
            {
                _zoomHintPill.Visibility = Visibility.Collapsed;
            }
        }

        private void OnPhotoStageMouseWheel(object sender, MouseWheelEventArgs e)
        {
            e.Handled = true;

            if (_photoImage.Source == null || _corruptCard.Visibility == Visibility.Visible) return;

            Point cursor = e.GetPosition(_photoStage);
            double factor = e.Delta > 0 ? ZoomWheelFactor : (1.0 / ZoomWheelFactor);
            ApplyZoomAt(cursor, _zoomScale * factor);
        }

        private void ApplyZoomAt(Point stagePoint, double targetScale)
        {
            if (targetScale < 1.04)
            {
                ResetZoom();
                return;
            }

            if (targetScale > MaxZoomScale)
            {
                targetScale = MaxZoomScale;
            }

            double oldScale = _zoomScale;
            double ratio = targetScale / oldScale;

            double rx = stagePoint.X - (_photoStage.ActualWidth * 0.5);
            double ry = stagePoint.Y - (_photoStage.ActualHeight * 0.5);

            _photoTranslate.X = rx - ratio * (rx - _photoTranslate.X);
            _photoTranslate.Y = ry - ratio * (ry - _photoTranslate.Y);

            _zoomScale = targetScale;
            _photoScale.ScaleX = _zoomScale;
            _photoScale.ScaleY = _zoomScale;

            ClampPanOffset();

            _photoImage.Cursor = Cursors.SizeAll;
            _zoomHintText.Text = string.Format("{0:0.0}x  •  Drag to pan  •  Double-click or 0 to reset", _zoomScale);
            _zoomHintPill.Visibility = Visibility.Visible;
        }

        private void OnPhotoStageMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (_photoImage.Source == null || _corruptCard.Visibility == Visibility.Visible) return;

            if (e.ClickCount == 2)
            {
                ResetZoom();
                e.Handled = true;
                return;
            }

            if (_zoomScale > MinZoomScale)
            {
                _isStageMouseDown = true;
                _lastDragPoint = e.GetPosition(_photoStage);
                _photoStage.CaptureMouse();
            }
        }

        private void OnPhotoStageMouseMove(object sender, MouseEventArgs e)
        {
            if (!_isStageMouseDown || _zoomScale <= MinZoomScale) return;

            Point current = e.GetPosition(_photoStage);
            double dx = current.X - _lastDragPoint.X;
            double dy = current.Y - _lastDragPoint.Y;
            _photoTranslate.X += dx;
            _photoTranslate.Y += dy;
            ClampPanOffset();
            _lastDragPoint = current;
        }

        private void OnPhotoStageMouseUp(object sender, MouseButtonEventArgs e)
        {
            if (!_isStageMouseDown) return;

            _isStageMouseDown = false;
            if (_photoStage.IsMouseCaptured)
            {
                _photoStage.ReleaseMouseCapture();
            }
        }

        private void ClampPanOffset()
        {
            double imgW = _photoImage.ActualWidth;
            double imgH = _photoImage.ActualHeight;
            double stageW = _photoStage.ActualWidth;
            double stageH = _photoStage.ActualHeight;

            double maxX = Math.Max(0.0, (imgW * _zoomScale - stageW) * 0.5 + 40.0);
            double maxY = Math.Max(0.0, (imgH * _zoomScale - stageH) * 0.5 + 40.0);

            if (_photoTranslate.X > maxX) _photoTranslate.X = maxX;
            if (_photoTranslate.X < -maxX) _photoTranslate.X = -maxX;
            if (_photoTranslate.Y > maxY) _photoTranslate.Y = maxY;
            if (_photoTranslate.Y < -maxY) _photoTranslate.Y = -maxY;
        }

        #endregion

        #endregion

        #region Review & Confirm View (Unified Dark Theme)

        private Grid BuildReviewView()
        {
            Grid host = new Grid();
            host.Background = UiTheme.BgCanvas;
            host.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // Header
            host.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) }); // Grid
            host.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // Bottom action bar

            // HEADER
            Border header = new Border();
            header.Background = UiTheme.SurfaceChrome;
            header.BorderBrush = UiTheme.BorderSubtle;
            header.BorderThickness = new Thickness(0, 0, 0, 1);
            header.Padding = new Thickness(38, 22, 38, 22);

            StackPanel headerStack = new StackPanel();

            _reviewHeaderText = new TextBlock();
            _reviewHeaderText.FontSize = 24;
            _reviewHeaderText.FontWeight = FontWeights.Bold;
            _reviewHeaderText.Foreground = UiTheme.TextPrimary;
            _reviewHeaderText.TextWrapping = TextWrapping.Wrap;
            headerStack.Children.Add(_reviewHeaderText);

            _reviewSubText = new TextBlock();
            _reviewSubText.Text = "Click any photo below if you've changed your mind and want to keep it instead.";
            _reviewSubText.FontSize = 16;
            _reviewSubText.Foreground = UiTheme.TextSecondary;
            _reviewSubText.Margin = new Thickness(0, 6, 0, 0);
            _reviewSubText.TextWrapping = TextWrapping.Wrap;
            headerStack.Children.Add(_reviewSubText);

            header.Child = headerStack;
            Grid.SetRow(header, 0);
            host.Children.Add(header);

            // THUMBNAIL AREA
            Grid centerArea = new Grid();
            centerArea.Background = UiTheme.BgCanvas;

            _reviewScroll = new ScrollViewer();
            _reviewScroll.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            _reviewScroll.HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
            _reviewScroll.Background = UiTheme.BgCanvas;
            _reviewScroll.Padding = new Thickness(28, 22, 28, 22);

            StackPanel reviewContentStack = new StackPanel();
            reviewContentStack.Orientation = Orientation.Vertical;

            // Optional Move-to-Folder summary card (shown whenever moves are queued)
            _reviewMoveSection = new Border();
            _reviewMoveSection.Background = UiTheme.SurfaceCard;
            _reviewMoveSection.BorderBrush = UiTheme.AccentBlueBorder;
            _reviewMoveSection.BorderThickness = new Thickness(1.25);
            _reviewMoveSection.CornerRadius = new CornerRadius(14);
            _reviewMoveSection.Padding = new Thickness(22, 18, 22, 18);
            _reviewMoveSection.Margin = new Thickness(10, 0, 10, 18);
            _reviewMoveSection.Visibility = Visibility.Collapsed;

            StackPanel moveCardStack = new StackPanel();

            Grid moveHeaderRow = new Grid();
            moveHeaderRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            moveHeaderRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            StackPanel moveTitleGroup = new StackPanel();
            moveTitleGroup.Orientation = Orientation.Horizontal;
            moveTitleGroup.VerticalAlignment = VerticalAlignment.Center;

            UIElement moveIcon = UiTheme.CreateFolderMoveIcon(UiTheme.AccentBlueText, 21);
            FrameworkElement moveIconFe = moveIcon as FrameworkElement;
            if (moveIconFe != null)
            {
                moveIconFe.Margin = new Thickness(0, 0, 10, 0);
                moveIconFe.VerticalAlignment = VerticalAlignment.Center;
            }
            moveTitleGroup.Children.Add(moveIcon);

            _reviewMoveTitleText = new TextBlock();
            _reviewMoveTitleText.Text = "Photos to Move";
            _reviewMoveTitleText.FontSize = 18;
            _reviewMoveTitleText.FontWeight = FontWeights.SemiBold;
            _reviewMoveTitleText.Foreground = UiTheme.TextPrimary;
            _reviewMoveTitleText.VerticalAlignment = VerticalAlignment.Center;
            moveTitleGroup.Children.Add(_reviewMoveTitleText);

            Grid.SetColumn(moveTitleGroup, 0);
            moveHeaderRow.Children.Add(moveTitleGroup);

            _reviewMoveToggleBtn = UiTheme.CreateStyledButton(
                "Hide previews",
                null,
                UiTheme.SurfaceElevated,
                UiTheme.SurfaceHover,
                UiTheme.SurfacePressed,
                UiTheme.TextSecondary,
                UiTheme.BorderStrong,
                13.5,
                FontWeights.Medium,
                8,
                new Thickness(12, 6, 12, 6));
            _reviewMoveToggleBtn.Click += OnToggleReviewMovePreviewsClicked;
            Grid.SetColumn(_reviewMoveToggleBtn, 1);
            moveHeaderRow.Children.Add(_reviewMoveToggleBtn);

            moveCardStack.Children.Add(moveHeaderRow);

            _reviewMoveListPanel = new StackPanel();
            _reviewMoveListPanel.Margin = new Thickness(0, 12, 0, 0);
            moveCardStack.Children.Add(_reviewMoveListPanel);

            _reviewMoveSection.Child = moveCardStack;
            reviewContentStack.Children.Add(_reviewMoveSection);

            _reviewBinSectionHeader = new TextBlock();
            _reviewBinSectionHeader.Text = "Photos marked to bin";
            _reviewBinSectionHeader.FontSize = 17;
            _reviewBinSectionHeader.FontWeight = FontWeights.SemiBold;
            _reviewBinSectionHeader.Foreground = UiTheme.TextSecondary;
            _reviewBinSectionHeader.Margin = new Thickness(12, 4, 12, 8);
            _reviewBinSectionHeader.Visibility = Visibility.Collapsed;
            reviewContentStack.Children.Add(_reviewBinSectionHeader);

            _reviewWrapPanel = new WrapPanel();
            _reviewWrapPanel.Orientation = Orientation.Horizontal;
            _reviewWrapPanel.HorizontalAlignment = HorizontalAlignment.Left;
            reviewContentStack.Children.Add(_reviewWrapPanel);

            _reviewScroll.Content = reviewContentStack;
            centerArea.Children.Add(_reviewScroll);

            // Empty state (dark card)
            _reviewEmptyState = new Border();
            _reviewEmptyState.Background = UiTheme.SurfaceCard;
            _reviewEmptyState.BorderBrush = UiTheme.BorderSubtle;
            _reviewEmptyState.BorderThickness = new Thickness(1);
            _reviewEmptyState.CornerRadius = new CornerRadius(16);
            _reviewEmptyState.Padding = new Thickness(44, 38, 44, 38);
            _reviewEmptyState.MaxWidth = 540;
            _reviewEmptyState.HorizontalAlignment = HorizontalAlignment.Center;
            _reviewEmptyState.VerticalAlignment = VerticalAlignment.Center;
            _reviewEmptyState.Effect = UiTheme.CreateCardShadow();
            _reviewEmptyState.Visibility = Visibility.Collapsed;

            StackPanel emptyStack = new StackPanel();
            emptyStack.HorizontalAlignment = HorizontalAlignment.Center;

            Border checkBadge = CreateCircleIconBadge(UiTheme.AccentGreenBg, UiTheme.KeepGreen, 68, UiTheme.CreateCheckIcon(UiTheme.KeptPillText, 34));
            checkBadge.Margin = new Thickness(0, 0, 0, 18);
            emptyStack.Children.Add(checkBadge);

            TextBlock emptyTitle = new TextBlock();
            emptyTitle.Text = "No photos marked to bin";
            emptyTitle.FontSize = 22;
            emptyTitle.FontWeight = FontWeights.SemiBold;
            emptyTitle.Foreground = UiTheme.TextPrimary;
            emptyTitle.HorizontalAlignment = HorizontalAlignment.Center;
            emptyTitle.Margin = new Thickness(0, 0, 0, 8);
            emptyStack.Children.Add(emptyTitle);

            TextBlock emptyMsg = new TextBlock();
            emptyMsg.Text = "Every photo you reviewed will stay right where it is in your folder.";
            emptyMsg.FontSize = 16.5;
            emptyMsg.Foreground = UiTheme.TextSecondary;
            emptyMsg.TextAlignment = TextAlignment.Center;
            emptyMsg.TextWrapping = TextWrapping.Wrap;
            emptyStack.Children.Add(emptyMsg);

            _reviewEmptyState.Child = emptyStack;
            centerArea.Children.Add(_reviewEmptyState);

            Grid.SetRow(centerArea, 1);
            host.Children.Add(centerArea);

            // BOTTOM BAR
            Border bottomBar = new Border();
            bottomBar.Background = UiTheme.SurfaceChrome;
            bottomBar.BorderBrush = UiTheme.BorderSubtle;
            bottomBar.BorderThickness = new Thickness(0, 1, 0, 0);
            bottomBar.Padding = new Thickness(38, 18, 38, 18);

            Grid bottomGrid = new Grid();
            bottomGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            bottomGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            _backToSortingButton = UiTheme.CreateStyledButton(
                "Back to Sorting",
                UiTheme.CreateUndoIcon(UiTheme.TextPrimary, 19),
                UiTheme.SurfaceElevated,
                UiTheme.SurfaceHover,
                UiTheme.SurfacePressed,
                UiTheme.TextPrimary,
                UiTheme.BorderStrong,
                17.5,
                FontWeights.SemiBold,
                12,
                new Thickness(24, 14, 26, 14));
            _backToSortingButton.HorizontalAlignment = HorizontalAlignment.Left;
            _backToSortingButton.Click += OnBackToSortingClicked;
            Grid.SetColumn(_backToSortingButton, 0);
            bottomGrid.Children.Add(_backToSortingButton);

            StackPanel rightBtns = new StackPanel();
            rightBtns.Orientation = Orientation.Horizontal;

            _confirmRecycleButton = UiTheme.CreateStyledButton(
                "Move Photos to Recycle Bin",
                UiTheme.CreateTrashIcon(Brushes.White, 22),
                UiTheme.BinRed,
                UiTheme.BinRedHover,
                UiTheme.BinRedPressed,
                Brushes.White,
                null,
                19.5,
                FontWeights.Bold,
                12,
                new Thickness(28, 15, 30, 15));
            _confirmRecycleButton.Click += OnConfirmOrganiseClicked;
            rightBtns.Children.Add(_confirmRecycleButton);

            _confirmMoveOnlyButton = UiTheme.CreateStyledButton(
                "Move Photos to Chosen Folders",
                UiTheme.CreateFolderMoveIcon(Brushes.White, 22),
                UiTheme.NeutralBlue,
                UiTheme.NeutralBlueHover,
                UiTheme.NeutralBluePressed,
                Brushes.White,
                null,
                19.5,
                FontWeights.Bold,
                12,
                new Thickness(28, 15, 30, 15));
            _confirmMoveOnlyButton.Visibility = Visibility.Collapsed;
            _confirmMoveOnlyButton.Click += OnConfirmOrganiseClicked;
            rightBtns.Children.Add(_confirmMoveOnlyButton);

            _confirmOrganiseButton = UiTheme.CreateStyledButton(
                "Confirm & Organise Photos",
                UiTheme.CreateCheckIcon(Brushes.White, 22),
                UiTheme.NeutralBlue,
                UiTheme.NeutralBlueHover,
                UiTheme.NeutralBluePressed,
                Brushes.White,
                null,
                19.5,
                FontWeights.Bold,
                12,
                new Thickness(28, 15, 30, 15));
            _confirmOrganiseButton.Visibility = Visibility.Collapsed;
            _confirmOrganiseButton.Click += OnConfirmOrganiseClicked;
            rightBtns.Children.Add(_confirmOrganiseButton);

            _finishKeepAllButton = UiTheme.CreateStyledButton(
                "Finish & Keep All Photos",
                UiTheme.CreateCheckIcon(Brushes.White, 22),
                UiTheme.KeepGreen,
                UiTheme.KeepGreenHover,
                UiTheme.KeepGreenPressed,
                Brushes.White,
                null,
                19.5,
                FontWeights.Bold,
                12,
                new Thickness(28, 15, 30, 15));
            _finishKeepAllButton.Visibility = Visibility.Collapsed;
            _finishKeepAllButton.Click += OnFinishKeepAllClicked;
            rightBtns.Children.Add(_finishKeepAllButton);

            Grid.SetColumn(rightBtns, 1);
            bottomGrid.Children.Add(rightBtns);

            bottomBar.Child = bottomGrid;
            Grid.SetRow(bottomBar, 2);
            host.Children.Add(bottomBar);

            return host;
        }

        private void OpenReviewScreen()
        {
            CancelReviewThumbLoader();
            _reviewWrapPanel.Children.Clear();
            _reviewMoveListPanel.Children.Clear();
            _reviewCards.Clear();
            _reviewDisplayPaths.Clear();
            _reviewMoveGroupRefs.Clear();
            _reviewMovePreviewsVisible = true;

            List<string> binPaths = new List<string>();
            if (_scanResult != null)
            {
                for (int i = 0; i < _scanResult.PhotoPaths.Count; i++)
                {
                    string path = _scanResult.PhotoPaths[i];
                    PhotoDecision d;
                    if (_decisions.TryGetValue(path, out d) && d == PhotoDecision.Bin)
                    {
                        binPaths.Add(path);
                    }
                }
            }

            int moveCount = BuildReviewMoveCardsAndQueueThumbs();

            if (binPaths.Count == 0 && moveCount == 0)
            {
                _reviewScroll.Visibility = Visibility.Collapsed;
                _reviewEmptyState.Visibility = Visibility.Visible;
                _reviewSubText.Visibility = Visibility.Collapsed;
            }
            else
            {
                _reviewScroll.Visibility = Visibility.Visible;
                _reviewEmptyState.Visibility = Visibility.Collapsed;

                if (binPaths.Count > 0 && moveCount > 0)
                {
                    _reviewSubText.Text = "Click any photo below if you've changed your mind and want to leave it where it is instead.";
                    _reviewSubText.Visibility = Visibility.Visible;
                }
                else if (binPaths.Count > 0)
                {
                    _reviewSubText.Text = "Click any photo below if you've changed your mind and want to keep it instead.";
                    _reviewSubText.Visibility = Visibility.Visible;
                }
                else
                {
                    _reviewSubText.Text = "Click any photo below if you've changed your mind and want to leave it in its original folder instead.";
                    _reviewSubText.Visibility = Visibility.Visible;
                }

                if (binPaths.Count > 0)
                {
                    _reviewWrapPanel.Visibility = Visibility.Visible;
                    _reviewBinSectionHeader.Visibility = moveCount > 0 ? Visibility.Visible : Visibility.Collapsed;

                    for (int i = 0; i < binPaths.Count; i++)
                    {
                        string filePath = binPaths[i];
                        _reviewDisplayPaths.Add(filePath);
                        Border card = CreateReviewThumbnailCard(filePath);
                        _reviewWrapPanel.Children.Add(card);
                    }
                }
                else
                {
                    _reviewWrapPanel.Visibility = Visibility.Collapsed;
                    _reviewBinSectionHeader.Visibility = Visibility.Collapsed;
                }

                if (_reviewDisplayPaths.Count > 0)
                {
                    StartReviewThumbLoader();
                }

                _reviewScroll.ScrollToTop();
            }

            UpdateReviewCounters();
            SwitchScreen(AppScreen.Review);
        }

        private void OnToggleReviewMovePreviewsClicked(object sender, RoutedEventArgs e)
        {
            _reviewMovePreviewsVisible = !_reviewMovePreviewsVisible;
            UiTheme.SetButtonLabel(
                _reviewMoveToggleBtn,
                _reviewMovePreviewsVisible ? "Hide previews" : "Show previews");

            Visibility vis = _reviewMovePreviewsVisible ? Visibility.Visible : Visibility.Collapsed;
            for (int i = 0; i < _reviewMoveGroupRefs.Count; i++)
            {
                if (_reviewMoveGroupRefs[i].ThumbPanel != null)
                {
                    _reviewMoveGroupRefs[i].ThumbPanel.Visibility = vis;
                }
            }
        }

        private Dictionary<string, List<string>> GroupQueuedMovesByFolder()
        {
            Dictionary<string, List<string>> grouped = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            if (_scanResult == null) return grouped;

            for (int i = 0; i < _scanResult.PhotoPaths.Count; i++)
            {
                string path = _scanResult.PhotoPaths[i];
                PhotoDecision d;
                string dest;
                if (_decisions.TryGetValue(path, out d)
                    && d == PhotoDecision.Keep
                    && _moveDestinations.TryGetValue(path, out dest)
                    && !string.IsNullOrEmpty(dest))
                {
                    List<string> list;
                    if (!grouped.TryGetValue(dest, out list))
                    {
                        list = new List<string>();
                        grouped[dest] = list;
                    }
                    list.Add(path);
                }
            }

            return grouped;
        }

        private int BuildReviewMoveCardsAndQueueThumbs()
        {
            if (_reviewMoveSection == null || _reviewMoveListPanel == null) return 0;

            Dictionary<string, List<string>> grouped = GroupQueuedMovesByFolder();
            int totalMoves = 0;
            foreach (KeyValuePair<string, List<string>> kv in grouped)
            {
                totalMoves += kv.Value.Count;
            }

            if (totalMoves == 0)
            {
                _reviewMoveSection.Visibility = Visibility.Collapsed;
                return 0;
            }

            _reviewMoveSection.Visibility = Visibility.Visible;
            _reviewMoveTitleText.Text = string.Format("Photos to Move ({0})", totalMoves);
            UiTheme.SetButtonLabel(
                _reviewMoveToggleBtn,
                _reviewMovePreviewsVisible ? "Hide previews" : "Show previews");

            _reviewMoveListPanel.Children.Clear();
            _reviewMoveGroupRefs.Clear();

            // Order by user's sidebar list first, then any extra folders
            List<string> orderedFolders = new List<string>();
            HashSet<string> added = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            for (int i = 0; i < _savedMoveFolders.Count; i++)
            {
                string f = _savedMoveFolders[i];
                if (grouped.ContainsKey(f) && added.Add(f))
                {
                    orderedFolders.Add(f);
                }
            }
            foreach (string f in grouped.Keys)
            {
                if (added.Add(f))
                {
                    orderedFolders.Add(f);
                }
            }

            for (int i = 0; i < orderedFolders.Count; i++)
            {
                string destFolder = orderedFolders[i];
                List<string> files = grouped[destFolder];

                Border rowBox = new Border();
                rowBox.Background = UiTheme.SurfaceInset;
                rowBox.BorderBrush = UiTheme.BorderSubtle;
                rowBox.BorderThickness = new Thickness(1);
                rowBox.CornerRadius = new CornerRadius(12);
                rowBox.Padding = new Thickness(16, 12, 16, 12);
                rowBox.Margin = new Thickness(0, i == 0 ? 0 : 12, 0, 0);

                StackPanel rowStack = new StackPanel();

                TextBlock summaryLine = new TextBlock();
                summaryLine.Text = string.Format(
                    "{0}  →  {1}",
                    UiTheme.Plural(files.Count, "photo", "photos"),
                    GetFolderDisplayName(destFolder));
                summaryLine.FontSize = 16;
                summaryLine.FontWeight = FontWeights.SemiBold;
                summaryLine.Foreground = UiTheme.TextPrimary;
                rowStack.Children.Add(summaryLine);

                TextBlock pathLine = new TextBlock();
                pathLine.Text = destFolder;
                pathLine.FontSize = 12.5;
                pathLine.Foreground = UiTheme.TextMuted;
                pathLine.TextTrimming = TextTrimming.CharacterEllipsis;
                pathLine.Margin = new Thickness(0, 2, 0, 0);
                rowStack.Children.Add(pathLine);

                WrapPanel moveThumbs = new WrapPanel();
                moveThumbs.Orientation = Orientation.Horizontal;
                moveThumbs.HorizontalAlignment = HorizontalAlignment.Left;
                moveThumbs.Margin = new Thickness(-8, 10, -8, -4);
                moveThumbs.Visibility = _reviewMovePreviewsVisible ? Visibility.Visible : Visibility.Collapsed;

                for (int j = 0; j < files.Count; j++)
                {
                    string filePath = files[j];
                    _reviewDisplayPaths.Add(filePath);
                    Border moveCard = CreateReviewMoveThumbnailCard(filePath, destFolder);
                    moveThumbs.Children.Add(moveCard);
                }

                rowStack.Children.Add(moveThumbs);
                rowBox.Child = rowStack;
                _reviewMoveListPanel.Children.Add(rowBox);

                ReviewMoveGroupRefs groupRefs = new ReviewMoveGroupRefs();
                groupRefs.DestinationFolder = destFolder;
                groupRefs.SummaryText = summaryLine;
                groupRefs.ThumbPanel = moveThumbs;
                groupRefs.PhotoPaths = new List<string>(files);
                _reviewMoveGroupRefs.Add(groupRefs);
            }

            return totalMoves;
        }

        private Border CreateReviewMoveThumbnailCard(string filePath, string destinationFolder)
        {
            bool knownUnreadable = _unreadableFiles.Contains(filePath);
            string destName = GetFolderDisplayName(destinationFolder);

            Border outer = new Border();
            outer.Width = 224;
            outer.Background = UiTheme.SurfaceCard;
            outer.BorderBrush = knownUnreadable ? UiTheme.AccentAmberBorder : UiTheme.AccentBlueBorder;
            outer.BorderThickness = new Thickness(1.75);
            outer.CornerRadius = new CornerRadius(14);
            outer.Padding = new Thickness(10);
            outer.Margin = new Thickness(8);
            outer.Cursor = Cursors.Hand;
            outer.Effect = UiTheme.CreateSubtleShadow();
            outer.ToolTip = knownUnreadable
                ? string.Format("Unreadable file — moving to {0}.\nClick to leave it in its original folder instead.", destName)
                : string.Format("Moving to {0} — click to leave it in its original folder instead", destName);

            StackPanel stack = new StackPanel();

            Border thumbFrame = new Border();
            thumbFrame.Width = 200;
            thumbFrame.Height = 166;
            thumbFrame.CornerRadius = new CornerRadius(10);
            thumbFrame.Background = UiTheme.BgCanvas;
            thumbFrame.ClipToBounds = true;

            Grid thumbGrid = new Grid();
            thumbGrid.Clip = new RectangleGeometry(new Rect(0, 0, 200, 166), 10, 10);

            Border placeholder = new Border();
            placeholder.Background = UiTheme.SurfaceInset;
            UIElement phIcon = UiTheme.CreateBrokenPhotoIcon(UiTheme.TextMuted, 34);
            FrameworkElement phFe = phIcon as FrameworkElement;
            if (phFe != null)
            {
                phFe.HorizontalAlignment = HorizontalAlignment.Center;
                phFe.VerticalAlignment = VerticalAlignment.Center;
            }
            placeholder.Child = phIcon;
            thumbGrid.Children.Add(placeholder);

            Image thumbImg = new Image();
            thumbImg.Stretch = Stretch.Uniform;
            thumbImg.HorizontalAlignment = HorizontalAlignment.Center;
            thumbImg.VerticalAlignment = VerticalAlignment.Center;
            RenderOptions.SetBitmapScalingMode(thumbImg, BitmapScalingMode.HighQuality);
            thumbGrid.Children.Add(thumbImg);

            Border keptOverlay = new Border();
            keptOverlay.Background = UiTheme.KeptVeilBg;
            keptOverlay.Visibility = Visibility.Collapsed;
            thumbGrid.Children.Add(keptOverlay);

            Border unreadablePill = new Border();
            unreadablePill.Background = UiTheme.AccentAmberBg;
            unreadablePill.BorderBrush = UiTheme.AccentAmberBorder;
            unreadablePill.BorderThickness = new Thickness(1);
            unreadablePill.CornerRadius = new CornerRadius(8);
            unreadablePill.Padding = new Thickness(7, 3, 8, 3);
            unreadablePill.HorizontalAlignment = HorizontalAlignment.Left;
            unreadablePill.VerticalAlignment = VerticalAlignment.Top;
            unreadablePill.Margin = new Thickness(7);
            unreadablePill.Visibility = knownUnreadable ? Visibility.Visible : Visibility.Collapsed;

            StackPanel warnStack = new StackPanel();
            warnStack.Orientation = Orientation.Horizontal;
            UIElement warnIcon = UiTheme.CreateWarningTriangleIcon(UiTheme.AccentAmberText, 13);
            FrameworkElement warnFe = warnIcon as FrameworkElement;
            if (warnFe != null)
            {
                warnFe.Margin = new Thickness(0, 0, 5, 0);
                warnFe.VerticalAlignment = VerticalAlignment.Center;
            }
            warnStack.Children.Add(warnIcon);

            TextBlock warnText = new TextBlock();
            warnText.Text = "Unreadable";
            warnText.FontSize = 12;
            warnText.FontWeight = FontWeights.SemiBold;
            warnText.Foreground = UiTheme.AccentAmberText;
            warnText.VerticalAlignment = VerticalAlignment.Center;
            warnStack.Children.Add(warnText);

            unreadablePill.Child = warnStack;
            thumbGrid.Children.Add(unreadablePill);

            // Top-right status pill ("Move" / "Staying")
            Border statusPill = new Border();
            statusPill.Background = UiTheme.NeutralBlue;
            statusPill.CornerRadius = new CornerRadius(8);
            statusPill.Padding = new Thickness(10, 4, 10, 4);
            statusPill.HorizontalAlignment = HorizontalAlignment.Right;
            statusPill.VerticalAlignment = VerticalAlignment.Top;
            statusPill.Margin = new Thickness(7);

            TextBlock statusText = new TextBlock();
            statusText.Text = "Move";
            statusText.FontSize = 13;
            statusText.FontWeight = FontWeights.SemiBold;
            statusText.Foreground = Brushes.White;
            statusPill.Child = statusText;
            thumbGrid.Children.Add(statusPill);

            thumbFrame.Child = thumbGrid;
            stack.Children.Add(thumbFrame);

            TextBlock nameText = new TextBlock();
            nameText.Text = Path.GetFileName(filePath);
            nameText.FontSize = 14.5;
            nameText.FontWeight = FontWeights.Medium;
            nameText.Foreground = UiTheme.TextPrimary;
            nameText.TextTrimming = TextTrimming.CharacterEllipsis;
            nameText.Margin = new Thickness(2, 9, 2, 2);
            stack.Children.Add(nameText);

            outer.Child = stack;

            ReviewCardRefs refs = new ReviewCardRefs();
            refs.OuterCard = outer;
            refs.Thumbnail = thumbImg;
            refs.PlaceholderBox = placeholder;
            refs.StatusPill = statusPill;
            refs.StatusPillText = statusText;
            refs.UnreadablePill = unreadablePill;
            refs.KeptOverlay = keptOverlay;
            refs.IsMoveCard = true;
            refs.OriginalMoveFolder = destinationFolder;
            _reviewCards[filePath] = refs;

            outer.MouseLeftButtonUp += (s, e) => ToggleReviewMovePhoto(filePath);
            outer.MouseEnter += (s, e) =>
            {
                bool isMoving = _moveDestinations.ContainsKey(filePath);
                outer.Background = isMoving ? UiTheme.SurfaceElevated : UiTheme.KeptPillBg;
            };
            outer.MouseLeave += (s, e) =>
            {
                bool isMoving = _moveDestinations.ContainsKey(filePath);
                outer.Background = isMoving ? UiTheme.SurfaceCard : UiTheme.AccentGreenBg;
            };

            return outer;
        }

        private void ToggleReviewMovePhoto(string filePath)
        {
            ReviewCardRefs refs;
            if (!_reviewCards.TryGetValue(filePath, out refs) || !refs.IsMoveCard) return;

            bool currentlyMoving = _moveDestinations.ContainsKey(filePath);
            bool isUnreadable = _unreadableFiles.Contains(filePath);
            string destName = GetFolderDisplayName(refs.OriginalMoveFolder);

            if (currentlyMoving)
            {
                _moveDestinations.Remove(filePath);
                refs.OuterCard.Background = UiTheme.AccentGreenBg;
                refs.OuterCard.BorderBrush = UiTheme.KeepGreen;
                refs.OuterCard.ToolTip = string.Format("Staying in original folder — click again to move to {0}", destName);
                refs.StatusPill.Background = UiTheme.KeepGreen;
                refs.StatusPillText.Text = "Staying";
                refs.KeptOverlay.Visibility = Visibility.Visible;
            }
            else
            {
                _decisions[filePath] = PhotoDecision.Keep;
                _moveDestinations[filePath] = refs.OriginalMoveFolder;
                refs.OuterCard.Background = UiTheme.SurfaceCard;
                refs.OuterCard.BorderBrush = isUnreadable ? UiTheme.AccentAmberBorder : UiTheme.AccentBlueBorder;
                refs.OuterCard.ToolTip = isUnreadable
                    ? string.Format("Unreadable file — moving to {0}.\nClick to leave it in its original folder instead.", destName)
                    : string.Format("Moving to {0} — click to leave it in its original folder instead", destName);
                refs.StatusPill.Background = UiTheme.NeutralBlue;
                refs.StatusPillText.Text = "Move";
                refs.KeptOverlay.Visibility = Visibility.Collapsed;
            }

            UpdateReviewCounters();
        }

        private Border CreateReviewThumbnailCard(string filePath)
        {
            bool knownUnreadable = _unreadableFiles.Contains(filePath);

            Border outer = new Border();
            outer.Width = 224;
            outer.Background = UiTheme.SurfaceCard;
            outer.BorderBrush = knownUnreadable ? UiTheme.AccentAmberBorder : UiTheme.AccentRedBorder;
            outer.BorderThickness = new Thickness(1.75);
            outer.CornerRadius = new CornerRadius(14);
            outer.Padding = new Thickness(10);
            outer.Margin = new Thickness(10);
            outer.Cursor = Cursors.Hand;
            outer.Effect = UiTheme.CreateSubtleShadow();
            outer.ToolTip = knownUnreadable
                ? "Unreadable file — double-check before moving to Recycle Bin.\nClick to keep this photo instead."
                : "Click to keep this photo instead";

            StackPanel stack = new StackPanel();

            Border thumbFrame = new Border();
            thumbFrame.Width = 200;
            thumbFrame.Height = 166;
            thumbFrame.CornerRadius = new CornerRadius(10);
            thumbFrame.Background = UiTheme.BgCanvas;
            thumbFrame.ClipToBounds = true;

            Grid thumbGrid = new Grid();
            thumbGrid.Clip = new RectangleGeometry(new Rect(0, 0, 200, 166), 10, 10);

            Border placeholder = new Border();
            placeholder.Background = UiTheme.SurfaceInset;
            UIElement phIcon = UiTheme.CreateBrokenPhotoIcon(UiTheme.TextMuted, 34);
            FrameworkElement phFe = phIcon as FrameworkElement;
            if (phFe != null)
            {
                phFe.HorizontalAlignment = HorizontalAlignment.Center;
                phFe.VerticalAlignment = VerticalAlignment.Center;
            }
            placeholder.Child = phIcon;
            thumbGrid.Children.Add(placeholder);

            Image thumbImg = new Image();
            thumbImg.Stretch = Stretch.Uniform;
            thumbImg.HorizontalAlignment = HorizontalAlignment.Center;
            thumbImg.VerticalAlignment = VerticalAlignment.Center;
            RenderOptions.SetBitmapScalingMode(thumbImg, BitmapScalingMode.HighQuality);
            thumbGrid.Children.Add(thumbImg);

            Border keptOverlay = new Border();
            keptOverlay.Background = UiTheme.KeptVeilBg;
            keptOverlay.Visibility = Visibility.Collapsed;
            thumbGrid.Children.Add(keptOverlay);

            // Top-left warning pill for unreadable files
            Border unreadablePill = new Border();
            unreadablePill.Background = UiTheme.AccentAmberBg;
            unreadablePill.BorderBrush = UiTheme.AccentAmberBorder;
            unreadablePill.BorderThickness = new Thickness(1);
            unreadablePill.CornerRadius = new CornerRadius(8);
            unreadablePill.Padding = new Thickness(7, 3, 8, 3);
            unreadablePill.HorizontalAlignment = HorizontalAlignment.Left;
            unreadablePill.VerticalAlignment = VerticalAlignment.Top;
            unreadablePill.Margin = new Thickness(7);
            unreadablePill.Visibility = knownUnreadable ? Visibility.Visible : Visibility.Collapsed;

            StackPanel warnStack = new StackPanel();
            warnStack.Orientation = Orientation.Horizontal;
            UIElement warnIcon = UiTheme.CreateWarningTriangleIcon(UiTheme.AccentAmberText, 13);
            FrameworkElement warnFe = warnIcon as FrameworkElement;
            if (warnFe != null)
            {
                warnFe.Margin = new Thickness(0, 0, 5, 0);
                warnFe.VerticalAlignment = VerticalAlignment.Center;
            }
            warnStack.Children.Add(warnIcon);

            TextBlock warnText = new TextBlock();
            warnText.Text = "Unreadable";
            warnText.FontSize = 12;
            warnText.FontWeight = FontWeights.SemiBold;
            warnText.Foreground = UiTheme.AccentAmberText;
            warnText.VerticalAlignment = VerticalAlignment.Center;
            warnStack.Children.Add(warnText);

            unreadablePill.Child = warnStack;
            thumbGrid.Children.Add(unreadablePill);

            // Top-right status pill ("Bin" / "Keeping")
            Border statusPill = new Border();
            statusPill.Background = UiTheme.BinRed;
            statusPill.CornerRadius = new CornerRadius(8);
            statusPill.Padding = new Thickness(10, 4, 10, 4);
            statusPill.HorizontalAlignment = HorizontalAlignment.Right;
            statusPill.VerticalAlignment = VerticalAlignment.Top;
            statusPill.Margin = new Thickness(7);

            TextBlock statusText = new TextBlock();
            statusText.Text = "Bin";
            statusText.FontSize = 13;
            statusText.FontWeight = FontWeights.SemiBold;
            statusText.Foreground = Brushes.White;
            statusPill.Child = statusText;
            thumbGrid.Children.Add(statusPill);

            thumbFrame.Child = thumbGrid;
            stack.Children.Add(thumbFrame);

            TextBlock nameText = new TextBlock();
            nameText.Text = Path.GetFileName(filePath);
            nameText.FontSize = 14.5;
            nameText.FontWeight = FontWeights.Medium;
            nameText.Foreground = UiTheme.TextPrimary;
            nameText.TextTrimming = TextTrimming.CharacterEllipsis;
            nameText.Margin = new Thickness(2, 9, 2, 2);
            stack.Children.Add(nameText);

            outer.Child = stack;

            ReviewCardRefs refs = new ReviewCardRefs();
            refs.OuterCard = outer;
            refs.Thumbnail = thumbImg;
            refs.PlaceholderBox = placeholder;
            refs.StatusPill = statusPill;
            refs.StatusPillText = statusText;
            refs.UnreadablePill = unreadablePill;
            refs.KeptOverlay = keptOverlay;
            _reviewCards[filePath] = refs;

            outer.MouseLeftButtonUp += (s, e) => ToggleReviewPhoto(filePath);
            outer.MouseEnter += (s, e) =>
            {
                PhotoDecision d;
                bool isKept = _decisions.TryGetValue(filePath, out d) && d == PhotoDecision.Keep;
                outer.Background = isKept ? UiTheme.KeptPillBg : UiTheme.SurfaceElevated;
            };
            outer.MouseLeave += (s, e) =>
            {
                PhotoDecision d;
                bool isKept = _decisions.TryGetValue(filePath, out d) && d == PhotoDecision.Keep;
                outer.Background = isKept ? UiTheme.AccentGreenBg : UiTheme.SurfaceCard;
            };

            return outer;
        }

        private void ToggleReviewPhoto(string filePath)
        {
            PhotoDecision current;
            _decisions.TryGetValue(filePath, out current);

            PhotoDecision next = (current == PhotoDecision.Bin) ? PhotoDecision.Keep : PhotoDecision.Bin;
            _decisions[filePath] = next;

            ReviewCardRefs refs;
            if (_reviewCards.TryGetValue(filePath, out refs))
            {
                bool isUnreadable = _unreadableFiles.Contains(filePath);
                if (next == PhotoDecision.Keep)
                {
                    refs.OuterCard.Background = UiTheme.AccentGreenBg;
                    refs.OuterCard.BorderBrush = UiTheme.KeepGreen;
                    refs.OuterCard.ToolTip = "Keeping this photo — click again to mark to bin";
                    refs.StatusPill.Background = UiTheme.KeepGreen;
                    refs.StatusPillText.Text = "Keeping";
                    refs.KeptOverlay.Visibility = Visibility.Visible;
                }
                else
                {
                    refs.OuterCard.Background = UiTheme.SurfaceCard;
                    refs.OuterCard.BorderBrush = isUnreadable ? UiTheme.AccentAmberBorder : UiTheme.AccentRedBorder;
                    refs.OuterCard.ToolTip = isUnreadable
                        ? "Unreadable file — double-check before moving to Recycle Bin.\nClick to keep this photo instead."
                        : "Click to keep this photo instead";
                    refs.StatusPill.Background = UiTheme.BinRed;
                    refs.StatusPillText.Text = "Bin";
                    refs.KeptOverlay.Visibility = Visibility.Collapsed;
                }
            }

            UpdateReviewCounters();
        }

        private void UpdateReviewCounters()
        {
            int binCount = CountByDecision(PhotoDecision.Bin);
            int keptCount = CountByDecision(PhotoDecision.Keep);
            int moveCount = CountQueuedMoves();
            int stayCount = Math.Max(0, keptCount - moveCount);

            if (_reviewMoveGroupRefs.Count > 0)
            {
                _reviewMoveTitleText.Text = string.Format("Photos to Move ({0})", moveCount);
                for (int i = 0; i < _reviewMoveGroupRefs.Count; i++)
                {
                    ReviewMoveGroupRefs group = _reviewMoveGroupRefs[i];
                    int activeInGroup = 0;
                    for (int j = 0; j < group.PhotoPaths.Count; j++)
                    {
                        string p = group.PhotoPaths[j];
                        string dest;
                        if (_moveDestinations.TryGetValue(p, out dest)
                            && string.Equals(dest, group.DestinationFolder, StringComparison.OrdinalIgnoreCase))
                        {
                            activeInGroup++;
                        }
                    }

                    group.SummaryText.Text = string.Format(
                        "{0}  →  {1}",
                        UiTheme.Plural(activeInGroup, "photo", "photos"),
                        GetFolderDisplayName(group.DestinationFolder));
                }
            }

            if (moveCount > 0 || _reviewMoveGroupRefs.Count > 0)
            {
                _reviewHeaderText.Text = string.Format(
                    "You marked {0} to bin, {1} to move, and {2} to stay where they are.",
                    UiTheme.Plural(binCount, "photo", "photos"),
                    UiTheme.Plural(moveCount, "photo", "photos"),
                    UiTheme.Plural(stayCount, "photo", "photos"));
            }
            else
            {
                _reviewHeaderText.Text = string.Format(
                    "You marked {0} to bin and kept {1}.",
                    UiTheme.Plural(binCount, "photo", "photos"),
                    UiTheme.Plural(keptCount, "photo", "photos"));
            }

            _confirmRecycleButton.Visibility = Visibility.Collapsed;
            _confirmMoveOnlyButton.Visibility = Visibility.Collapsed;
            _confirmOrganiseButton.Visibility = Visibility.Collapsed;
            _finishKeepAllButton.Visibility = Visibility.Collapsed;

            if (binCount > 0 && moveCount > 0)
            {
                _confirmOrganiseButton.Visibility = Visibility.Visible;
            }
            else if (binCount > 0)
            {
                UiTheme.SetButtonLabel(
                    _confirmRecycleButton,
                    string.Format("Move {0} to Recycle Bin", UiTheme.Plural(binCount, "Photo", "Photos")));
                _confirmRecycleButton.Visibility = Visibility.Visible;
            }
            else if (moveCount > 0)
            {
                UiTheme.SetButtonLabel(
                    _confirmMoveOnlyButton,
                    string.Format("Move {0} to Chosen Folders", UiTheme.Plural(moveCount, "Photo", "Photos")));
                _confirmMoveOnlyButton.Visibility = Visibility.Visible;
            }
            else
            {
                _finishKeepAllButton.Visibility = Visibility.Visible;
            }
        }

        private void StartReviewThumbLoader()
        {
            CancelReviewThumbLoader();
            _reviewThumbCts = new CancellationTokenSource();
            CancellationToken token = _reviewThumbCts.Token;

            List<string> pathsSnapshot = new List<string>(_reviewDisplayPaths);

            Task.Run(() =>
            {
                SemaphoreSlim gate = new SemaphoreSlim(4);
                List<Task> tasks = new List<Task>();

                for (int i = 0; i < pathsSnapshot.Count; i++)
                {
                    if (token.IsCancellationRequested) break;
                    string p = pathsSnapshot[i];

                    gate.Wait(token);
                    Task t = Task.Run(() =>
                    {
                        try
                        {
                            if (token.IsCancellationRequested) return;
                            BitmapSource thumb = PhotoLoader.LoadThumbnail(p, 360);
                            if (token.IsCancellationRequested) return;

                            Dispatcher.BeginInvoke(new Action(() =>
                            {
                                ReviewCardRefs refs;
                                if (_reviewCards.TryGetValue(p, out refs))
                                {
                                    if (thumb != null)
                                    {
                                        refs.Thumbnail.Source = thumb;
                                        refs.PlaceholderBox.Visibility = Visibility.Collapsed;
                                    }
                                    else
                                    {
                                        _unreadableFiles.Add(p);
                                        refs.UnreadablePill.Visibility = Visibility.Visible;
                                        if (refs.IsMoveCard)
                                        {
                                            if (_moveDestinations.ContainsKey(p))
                                            {
                                                refs.OuterCard.BorderBrush = UiTheme.AccentAmberBorder;
                                                refs.OuterCard.ToolTip = string.Format(
                                                    "Unreadable file — moving to {0}.\nClick to leave it in its original folder instead.",
                                                    GetFolderDisplayName(refs.OriginalMoveFolder));
                                            }
                                        }
                                        else
                                        {
                                            PhotoDecision d;
                                            bool isKept = _decisions.TryGetValue(p, out d) && d == PhotoDecision.Keep;
                                            if (!isKept)
                                            {
                                                refs.OuterCard.BorderBrush = UiTheme.AccentAmberBorder;
                                                refs.OuterCard.ToolTip = "Unreadable file — double-check before moving to Recycle Bin.\nClick to keep this photo instead.";
                                            }
                                        }
                                    }
                                }
                            }));
                        }
                        finally
                        {
                            gate.Release();
                        }
                    }, token);
                    tasks.Add(t);
                }

                try
                {
                    Task.WaitAll(tasks.ToArray());
                }
                catch
                {
                    // Cancelled or finished
                }
                finally
                {
                    gate.Dispose();
                }
            }, token);
        }

        private void CancelReviewThumbLoader()
        {
            if (_reviewThumbCts != null)
            {
                try { _reviewThumbCts.Cancel(); } catch { }
                try { _reviewThumbCts.Dispose(); } catch { }
                _reviewThumbCts = null;
            }
        }

        private void OnBackToSortingClicked(object sender, RoutedEventArgs e)
        {
            CancelReviewThumbLoader();
            if (_scanResult == null || _scanResult.PhotoPaths.Count == 0)
            {
                SwitchScreen(AppScreen.Home);
                return;
            }

            if (_currentIndex >= _scanResult.PhotoPaths.Count)
            {
                _currentIndex = _scanResult.PhotoPaths.Count - 1;
            }

            SwitchScreen(AppScreen.Sorting);
            LoadCurrentPhoto();
        }

        private void OnConfirmOrganiseClicked(object sender, RoutedEventArgs e)
        {
            if (_isRecycling) return;

            List<string> toBin = new List<string>();
            List<MoveRequest> toMove = new List<MoveRequest>();

            if (_scanResult != null)
            {
                for (int i = 0; i < _scanResult.PhotoPaths.Count; i++)
                {
                    string path = _scanResult.PhotoPaths[i];
                    PhotoDecision d;
                    if (_decisions.TryGetValue(path, out d))
                    {
                        if (d == PhotoDecision.Bin)
                        {
                            toBin.Add(path);
                        }
                        else if (d == PhotoDecision.Keep)
                        {
                            string dest;
                            if (_moveDestinations.TryGetValue(path, out dest) && !string.IsNullOrEmpty(dest))
                            {
                                MoveRequest req = new MoveRequest();
                                req.SourcePath = path;
                                req.DestinationFolder = dest;
                                toMove.Add(req);
                            }
                        }
                    }
                }
            }

            int totalWork = toBin.Count + toMove.Count;
            if (totalWork == 0)
            {
                FinishSessionAndShowComplete(new OrganiseResult());
                return;
            }

            _isRecycling = true;
            CancelReviewThumbLoader();
            _photoLoader.ClearCache();
            _photoImage.Source = null;

            if (toBin.Count > 0 && toMove.Count > 0)
            {
                _busyTitleText.Text = "Organising your photos...";
            }
            else if (toMove.Count > 0)
            {
                _busyTitleText.Text = "Moving photos to your chosen folders...";
            }
            else
            {
                _busyTitleText.Text = "Moving photos to the Recycle Bin...";
            }

            _busyDetailText.Text = string.Format("0 of {0}", totalWork);
            _busyOverlay.Visibility = Visibility.Visible;

            Task.Run(() =>
            {
                OrganiseResult combined = new OrganiseResult();
                int completedSoFar = 0;

                if (toBin.Count > 0)
                {
                    RecycleResult binRes = NativeShell.MoveFilesToRecycleBin(toBin, (done, subTotal) =>
                    {
                        int overall = done;
                        Dispatcher.BeginInvoke(new Action(() =>
                        {
                            _busyDetailText.Text = string.Format("{0} of {1}", overall, totalWork);
                        }));
                    });
                    combined.BinnedCount = binRes.MovedCount;
                    combined.BinFailedFiles.AddRange(binRes.FailedFiles);
                    completedSoFar += toBin.Count;
                }

                if (toMove.Count > 0)
                {
                    MoveBatchResult moveRes = NativeShell.MoveFilesToFolders(toMove, (done, subTotal) =>
                    {
                        int overall = completedSoFar + done;
                        Dispatcher.BeginInvoke(new Action(() =>
                        {
                            _busyDetailText.Text = string.Format("{0} of {1}", overall, totalWork);
                        }));
                    });
                    combined.MovedToFoldersCount = moveRes.MovedCount;
                    combined.AlreadyInFolderCount = moveRes.AlreadyInFolderCount;
                    foreach (KeyValuePair<string, int> kv in moveRes.MissingFolders)
                    {
                        combined.MissingFolders[kv.Key] = kv.Value;
                    }
                    combined.MoveFailedFiles.AddRange(moveRes.FailedFiles);
                }

                return combined;
            }).ContinueWith(t =>
            {
                OrganiseResult result = (t.IsFaulted || t.IsCanceled || t.Result == null)
                    ? new OrganiseResult()
                    : t.Result;

                Dispatcher.BeginInvoke(new Action(() =>
                {
                    _busyOverlay.Visibility = Visibility.Collapsed;
                    _isRecycling = false;
                    FinishSessionAndShowComplete(result);
                }));
            });
        }

        private void OnFinishKeepAllClicked(object sender, RoutedEventArgs e)
        {
            CancelReviewThumbLoader();
            FinishSessionAndShowComplete(new OrganiseResult());
        }

        private void FinishSessionAndShowComplete(OrganiseResult result)
        {
            if (_scanResult != null)
            {
                _sessionStore.ClearSession(_scanResult.FolderPath, _scanResult.IncludeSubfolders);
            }

            _decisions.Clear();
            _moveDestinations.Clear();
            _unreadableFiles.Clear();
            _undoStack.Clear();
            _currentCheckedFolder = null;
            _photoLoader.ClearCache();

            _completeTitleText.Text = "All done!";

            if (result.BinnedCount > 0 && result.MovedToFoldersCount > 0)
            {
                _completeBodyText.Text = string.Format(
                    "{0} moved to the Recycle Bin and {1} moved to your chosen folders.\nYou can still restore binned photos from the Recycle Bin if you ever change your mind.",
                    UiTheme.Plural(result.BinnedCount, "photo", "photos"),
                    UiTheme.Plural(result.MovedToFoldersCount, "photo", "photos"));
            }
            else if (result.BinnedCount > 0)
            {
                string pronoun = result.BinnedCount == 1 ? "it" : "them";
                _completeBodyText.Text = string.Format(
                    "{0} moved to the Recycle Bin.\nYou can still restore {1} from there if you ever change your mind.",
                    UiTheme.Plural(result.BinnedCount, "photo", "photos"),
                    pronoun);
            }
            else if (result.MovedToFoldersCount > 0)
            {
                _completeBodyText.Text = string.Format(
                    "{0} moved to your chosen folders.\nNothing was moved to the Recycle Bin.",
                    UiTheme.Plural(result.MovedToFoldersCount, "photo", "photos"));
            }
            else
            {
                _completeBodyText.Text = "All of your photos were kept safe.\nNothing was moved or sent to the Recycle Bin.";
            }

            List<string> notices = new List<string>();
            bool hasHardError = false;

            if (result.MissingFolders.Count > 0)
            {
                List<string> missingParts = new List<string>();
                foreach (KeyValuePair<string, int> kv in result.MissingFolders)
                {
                    missingParts.Add(string.Format(
                        "{0} ({1})",
                        GetFolderDisplayName(kv.Key),
                        UiTheme.Plural(kv.Value, "photo", "photos")));
                }

                notices.Add(string.Format(
                    "Some photos were left safely in their original folder because a chosen destination folder could no longer be found: {0}.",
                    string.Join(", ", missingParts)));
            }

            List<string> allFailed = new List<string>();
            allFailed.AddRange(result.BinFailedFiles);
            allFailed.AddRange(result.MoveFailedFiles);

            if (allFailed.Count > 0)
            {
                hasHardError = true;
                int showCount = Math.Min(allFailed.Count, 5);
                string sample = string.Join(", ", allFailed.GetRange(0, showCount));
                if (allFailed.Count > showCount)
                {
                    sample += string.Format(" (and {0} more)", allFailed.Count - showCount);
                }

                notices.Add(string.Format(
                    "Note: {0} could not be moved (it may be open in another program): {1}",
                    UiTheme.Plural(allFailed.Count, "photo", "photos"),
                    sample));
            }

            if (notices.Count > 0)
            {
                if (hasHardError)
                {
                    _completeWarningBox.Background = UiTheme.AccentRedBg;
                    _completeWarningBox.BorderBrush = UiTheme.AccentRedBorder;
                    _completeWarningText.Foreground = UiTheme.BinPillText;
                }
                else
                {
                    _completeWarningBox.Background = UiTheme.AccentAmberBg;
                    _completeWarningBox.BorderBrush = UiTheme.AccentAmberBorder;
                    _completeWarningText.Foreground = UiTheme.AccentAmberText;
                }

                _completeWarningText.Text = string.Join("\n\n", notices);
                _completeWarningBox.Visibility = Visibility.Visible;
            }
            else
            {
                _completeWarningBox.Visibility = Visibility.Collapsed;
            }

            SwitchScreen(AppScreen.Complete);
        }

        #endregion

        #region Complete View & Busy Overlay (Unified Dark Theme)

        private Grid BuildCompleteView()
        {
            Grid host = new Grid();
            host.Background = UiTheme.BgCanvas;

            Border card = new Border();
            card.Background = UiTheme.SurfaceCard;
            card.BorderBrush = UiTheme.BorderSubtle;
            card.BorderThickness = new Thickness(1);
            card.CornerRadius = new CornerRadius(16);
            card.Padding = new Thickness(48, 44, 48, 44);
            card.MaxWidth = 590;
            card.HorizontalAlignment = HorizontalAlignment.Center;
            card.VerticalAlignment = VerticalAlignment.Center;
            card.Effect = UiTheme.CreateCardShadow();

            StackPanel stack = new StackPanel();
            stack.HorizontalAlignment = HorizontalAlignment.Center;

            Border badge = CreateCircleIconBadge(UiTheme.AccentGreenBg, UiTheme.KeepGreen, 76, UiTheme.CreateCheckIcon(UiTheme.KeptPillText, 38));
            badge.Margin = new Thickness(0, 0, 0, 22);
            stack.Children.Add(badge);

            _completeTitleText = new TextBlock();
            _completeTitleText.Text = "All done!";
            _completeTitleText.FontSize = 30;
            _completeTitleText.FontWeight = FontWeights.Bold;
            _completeTitleText.Foreground = UiTheme.TextPrimary;
            _completeTitleText.HorizontalAlignment = HorizontalAlignment.Center;
            _completeTitleText.Margin = new Thickness(0, 0, 0, 12);
            stack.Children.Add(_completeTitleText);

            _completeBodyText = new TextBlock();
            _completeBodyText.FontSize = 17.5;
            _completeBodyText.Foreground = UiTheme.TextSecondary;
            _completeBodyText.TextAlignment = TextAlignment.Center;
            _completeBodyText.TextWrapping = TextWrapping.Wrap;
            _completeBodyText.LineHeight = 26;
            _completeBodyText.Margin = new Thickness(0, 0, 0, 24);
            stack.Children.Add(_completeBodyText);

            _completeWarningBox = new Border();
            _completeWarningBox.Background = UiTheme.AccentRedBg;
            _completeWarningBox.BorderBrush = UiTheme.AccentRedBorder;
            _completeWarningBox.BorderThickness = new Thickness(1);
            _completeWarningBox.CornerRadius = new CornerRadius(12);
            _completeWarningBox.Padding = new Thickness(16, 12, 16, 12);
            _completeWarningBox.Margin = new Thickness(0, 0, 0, 24);
            _completeWarningBox.Visibility = Visibility.Collapsed;

            _completeWarningText = new TextBlock();
            _completeWarningText.FontSize = 15;
            _completeWarningText.Foreground = UiTheme.BinPillText;
            _completeWarningText.TextWrapping = TextWrapping.Wrap;
            _completeWarningBox.Child = _completeWarningText;
            stack.Children.Add(_completeWarningBox);

            StackPanel btnRow = new StackPanel();
            btnRow.Orientation = Orientation.Horizontal;
            btnRow.HorizontalAlignment = HorizontalAlignment.Center;

            Button anotherBtn = UiTheme.CreateStyledButton(
                "Sort Another Folder",
                UiTheme.CreateFolderIcon(Brushes.White, 20),
                UiTheme.NeutralBlue,
                UiTheme.NeutralBlueHover,
                UiTheme.NeutralBluePressed,
                Brushes.White,
                null,
                18.5,
                FontWeights.SemiBold,
                12,
                new Thickness(26, 14, 28, 14));
            anotherBtn.Margin = new Thickness(0, 0, 14, 0);
            anotherBtn.Click += OnSortAnotherFolderClicked;
            btnRow.Children.Add(anotherBtn);

            Button closeBtn = UiTheme.CreateStyledButton(
                "Close",
                null,
                UiTheme.SurfaceElevated,
                UiTheme.SurfaceHover,
                UiTheme.SurfacePressed,
                UiTheme.TextPrimary,
                UiTheme.BorderStrong,
                18.5,
                FontWeights.Medium,
                12,
                new Thickness(28, 14, 28, 14));
            closeBtn.Click += (s, e) =>
            {
                _bypassClosePrompt = true;
                Close();
            };
            btnRow.Children.Add(closeBtn);

            stack.Children.Add(btnRow);
            card.Child = stack;
            host.Children.Add(card);
            return host;
        }

        private void OnSortAnotherFolderClicked(object sender, RoutedEventArgs e)
        {
            _scanResult = null;
            _pendingSavedSession = null;
            _folderSummaryBox.Visibility = Visibility.Collapsed;
            SwitchScreen(AppScreen.Home);
        }

        private Border BuildBusyOverlay()
        {
            Border scrim = new Border();
            scrim.Background = UiTheme.ScrimDark;
            scrim.Visibility = Visibility.Collapsed;

            Border card = new Border();
            card.Background = UiTheme.SurfaceCard;
            card.BorderBrush = UiTheme.BorderStrong;
            card.BorderThickness = new Thickness(1);
            card.CornerRadius = new CornerRadius(16);
            card.Padding = new Thickness(40, 32, 40, 32);
            card.HorizontalAlignment = HorizontalAlignment.Center;
            card.VerticalAlignment = VerticalAlignment.Center;
            card.Effect = UiTheme.CreateCardShadow();

            StackPanel stack = new StackPanel();
            stack.HorizontalAlignment = HorizontalAlignment.Center;

            _busyTitleText = new TextBlock();
            _busyTitleText.FontSize = 20;
            _busyTitleText.FontWeight = FontWeights.SemiBold;
            _busyTitleText.Foreground = UiTheme.TextPrimary;
            _busyTitleText.HorizontalAlignment = HorizontalAlignment.Center;
            _busyTitleText.Margin = new Thickness(0, 0, 0, 10);
            stack.Children.Add(_busyTitleText);

            _busyDetailText = new TextBlock();
            _busyDetailText.FontSize = 16.5;
            _busyDetailText.Foreground = UiTheme.TextSecondary;
            _busyDetailText.HorizontalAlignment = HorizontalAlignment.Center;
            stack.Children.Add(_busyDetailText);

            card.Child = stack;
            scrim.Child = card;
            return scrim;
        }

        private static Border CreateCircleIconBadge(Brush bg, Brush border, double size, UIElement icon)
        {
            Border circle = new Border();
            circle.Width = size;
            circle.Height = size;
            circle.CornerRadius = new CornerRadius(size * 0.5);
            circle.Background = bg;
            circle.BorderBrush = border;
            circle.BorderThickness = new Thickness(2);
            circle.HorizontalAlignment = HorizontalAlignment.Center;

            FrameworkElement fe = icon as FrameworkElement;
            if (fe != null)
            {
                fe.HorizontalAlignment = HorizontalAlignment.Center;
                fe.VerticalAlignment = VerticalAlignment.Center;
            }
            circle.Child = icon;
            return circle;
        }

        #endregion

        #region Navigation, Keyboard Shortcuts & Window Close

        private void SwitchScreen(AppScreen screen)
        {
            _currentScreen = screen;
            _homeView.Visibility = screen == AppScreen.Home ? Visibility.Visible : Visibility.Collapsed;
            _sortingView.Visibility = screen == AppScreen.Sorting ? Visibility.Visible : Visibility.Collapsed;
            _reviewView.Visibility = screen == AppScreen.Review ? Visibility.Visible : Visibility.Collapsed;
            _completeView.Visibility = screen == AppScreen.Complete ? Visibility.Visible : Visibility.Collapsed;

            Background = UiTheme.BgCanvas;
        }

        private void OnWindowPreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (_isRecycling) return;
            if (_currentScreen != AppScreen.Sorting) return;
            if (e.IsRepeat) return;

            if (e.Key == Key.Left)
            {
                e.Handled = true;
                NavigatePreviousPhoto();
            }
            else if (e.Key == Key.Right)
            {
                e.Handled = true;
                if (!string.IsNullOrEmpty(_currentCheckedFolder))
                {
                    string currentPath = GetCurrentPhotoPath();
                    PhotoDecision d;
                    string existingDest;
                    bool alreadySavedSame = !string.IsNullOrEmpty(currentPath)
                        && _decisions.TryGetValue(currentPath, out d) && d == PhotoDecision.Keep
                        && _moveDestinations.TryGetValue(currentPath, out existingDest)
                        && string.Equals(existingDest, _currentCheckedFolder, StringComparison.OrdinalIgnoreCase);

                    if (alreadySavedSame)
                    {
                        NavigateNextPhoto();
                    }
                    else
                    {
                        RecordDecisionAndAdvance(PhotoDecision.Keep);
                    }
                }
                else
                {
                    NavigateNextPhoto();
                }
            }
            else if (e.Key == Key.D)
            {
                e.Handled = true;
                RecordDecisionAndAdvance(PhotoDecision.Bin);
            }
            else if (e.Key == Key.K)
            {
                e.Handled = true;
                RecordDecisionAndAdvance(PhotoDecision.Keep);
            }
            else if (e.Key == Key.Z || e.Key == Key.Back)
            {
                e.Handled = true;
                PerformUndo();
            }
            else if (e.Key == Key.O)
            {
                e.Handled = true;
                OnOpenCurrentFolderClicked(this, new RoutedEventArgs());
            }
            else if (e.Key == Key.D0 || e.Key == Key.NumPad0 || e.Key == Key.R || (e.Key == Key.Escape && _zoomScale > MinZoomScale))
            {
                e.Handled = true;
                ResetZoom();
            }
        }

        private void OnWindowClosing(object sender, CancelEventArgs e)
        {
            if (_isRecycling)
            {
                e.Cancel = true;
                return;
            }

            if (_bypassClosePrompt)
            {
                CancelReviewThumbLoader();
                return;
            }

            if (_currentScreen == AppScreen.Sorting || _currentScreen == AppScreen.Review)
            {
                int binCount = CountByDecision(PhotoDecision.Bin);
                int keptCount = CountByDecision(PhotoDecision.Keep);
                int moveCount = CountQueuedMoves();

                if (binCount > 0 || moveCount > 0)
                {
                    ExitPromptDialog dialog = new ExitPromptDialog(this, binCount, moveCount);
                    dialog.ShowDialog();

                    if (dialog.Choice == ExitPromptChoice.ReviewNow)
                    {
                        e.Cancel = true;
                        if (_currentScreen != AppScreen.Review)
                        {
                            OpenReviewScreen();
                        }
                        return;
                    }
                    else if (dialog.Choice == ExitPromptChoice.SaveAndExit)
                    {
                        SaveCurrentProgress();
                        CancelReviewThumbLoader();
                        return;
                    }
                    else
                    {
                        e.Cancel = true;
                        return;
                    }
                }
                else if (keptCount > 0)
                {
                    SaveCurrentProgress();
                }
            }

            CancelReviewThumbLoader();
        }

        private void SaveCurrentProgress()
        {
            if (_scanResult == null || _scanResult.PhotoPaths.Count == 0) return;
            _sessionStore.SaveSession(
                _scanResult.FolderPath,
                _scanResult.IncludeSubfolders,
                _currentIndex,
                _scanResult.PhotoPaths,
                _decisions,
                _moveDestinations);
        }

        private int CountQueuedMoves()
        {
            int count = 0;
            foreach (KeyValuePair<string, string> kv in _moveDestinations)
            {
                if (string.IsNullOrEmpty(kv.Value)) continue;
                PhotoDecision d;
                if (_decisions.TryGetValue(kv.Key, out d) && d == PhotoDecision.Keep)
                {
                    count++;
                }
            }
            return count;
        }

        private int CountByDecision(PhotoDecision target)
        {
            int count = 0;
            foreach (KeyValuePair<string, PhotoDecision> kv in _decisions)
            {
                if (kv.Value == target)
                {
                    count++;
                }
            }
            return count;
        }

        #endregion
    }
}
