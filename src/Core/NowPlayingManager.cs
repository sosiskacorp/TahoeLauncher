using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace MacOSTahoe
{
    public enum MediaRepeatMode
    {
        None = 0,
        Track = 1,
        List = 2
    }

    public sealed class NowPlayingSessionItem
    {
        public string SourceAppId = "";
        public string SourceApp = "";
        public string Title = "";
        public string Artist = "";
        public bool IsPlaying = false;
        public bool IsSelected = false;
    }

    public class NowPlayingInfo
    {
        public string Title = "Музыка не играет";
        public string Artist = "Запустите Яндекс Музыку или плеер";
        public string Album = "";
        public string SourceApp = "Аудио";
        public string SourceAppId = "";
        public ImageSource CoverImage = null;
        public int PositionSeconds = 0;
        public int DurationSeconds = 0;
        public double PositionExactSeconds = 0.0;
        public double DurationExactSeconds = 0.0;
        public long StartTimeTicks = 0;
        public long EndTimeTicks = 0;
        public long MinSeekTimeTicks = 0;
        public long MaxSeekTimeTicks = 0;
        public double PlaybackRate = 1.0;
        public bool IsPlaying = false;
        public bool HasActiveMedia = false;
        public bool HasValidDuration = false;
        public bool IsLiveStream = false;
        public bool CanSeek = false;
        public bool CanNext = false;
        public bool CanPrevious = false;
        public bool CanShuffle = false;
        public bool CanRepeat = false;
        public bool IsShuffleActive = false;
        public MediaRepeatMode RepeatMode = MediaRepeatMode.None;
        public Color AccentColor = Color.FromRgb(10, 132, 255);
        public bool HasCustomAccent = false;
        public int SessionIndex = 0;
        public int SessionCount = 0;
        public List<NowPlayingSessionItem> Sessions = new List<NowPlayingSessionItem>();
    }

    /// <summary>
    /// Native in-process Windows SMTC (GlobalSystemMediaTransportControls) media controller
    /// with WinRT event subscriptions, (UtcNow - LastUpdatedTime) * PlaybackRate extrapolation,
    /// monotonic Stopwatch anchoring, interactive seek/shuffle/repeat, multi-session switching,
    /// in-memory artwork decoding, and dynamic artwork accent color extraction.
    /// </summary>
    public class NowPlayingManager
    {
        public static readonly NowPlayingManager Instance = new NowPlayingManager();
        public static readonly Color DefaultAccentColor = Color.FromRgb(10, 132, 255);

        public NowPlayingInfo CurrentInfo { get; private set; }
        public event Action MediaUpdated;

        private bool _showRemainingTime = false;
        public bool ShowRemainingTime
        {
            get { return _showRemainingTime; }
            set
            {
                if (_showRemainingTime != value)
                {
                    _showRemainingTime = value;
                    RaiseMediaUpdated();
                }
            }
        }

        private readonly DispatcherTimer _uiTimer;
        private readonly Stopwatch _monoClock = Stopwatch.StartNew();
        private readonly object _smtcLock = new object();

        // Active UI view reference counting (250ms timeline tick runs only while > 0)
        private int _activeViews = 0;
        private int _uiPollDivider = 0;
        private bool _started = false;
        private bool _stopped = false;
        private bool _isScrubbing = false;

        // WinRT reflection handles (resolved once)
        private bool _winRtResolved = false;
        private bool _winRtAvailable = false;
        private Type _mgrType;
        private Type _sessionType;
        private Type _mediaPropsType;
        private Type _playbackInfoType;
        private Type _controlsType;
        private Type _timelinePropsType;
        private Type _repeatEnumType;
        private Type _rasType;
        private MethodInfo _asTaskGenericMethod;
        private MethodInfo _asStreamForReadMethod;

        // Live WinRT SMTC manager & bound session + event tokens
        private object _smtcManager;
        private object _tokCurrentSessionChanged;
        private object _tokSessionsChanged;
        private object _boundSession;
        private object _tokMediaPropsChanged;
        private object _tokPlaybackInfoChanged;
        private object _tokTimelinePropsChanged;

        // Serialized background refresh worker state
        private int _refreshPending = 0;
        private int _refreshRunning = 0;
        private string _preferredSourceAppId = "";

        // Monotonic position anchoring & stale/seek guards
        private double _anchorPositionSec = 0.0;
        private long _anchorMonoMs = 0;
        private long _lastRawPosTicks = -1;
        private long _lastRawStartTicks = -1;
        private long _lastRawEndTicks = -1;
        private DateTime _lastRawUpdatedUtc = DateTime.MinValue;
        private string _lastTrackKey = "";
        private bool _lastPlaying = false;
        private double _pendingSeekTargetSec = -1.0;
        private long _pendingSeekUntilMonoMs = 0;

        // Artwork cache in memory (no temp files)
        private string _cachedArtTrackKey = "";
        private int _cachedArtByteLen = 0;
        private int _cachedArtHash = 0;
        private ImageSource _cachedCover = null;
        private Color _cachedAccent = DefaultAccentColor;
        private bool _cachedHasCustomAccent = false;

        public NowPlayingManager()
        {
            CurrentInfo = new NowPlayingInfo();
            _uiTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
            _uiTimer.Tick += OnUiTimerTick;
        }

        /// <summary>
        /// Starts passive event-driven SMTC monitoring once at shell startup (near-zero idle CPU).
        /// Safe to call repeatedly.
        /// </summary>
        public void Start()
        {
            lock (_smtcLock)
            {
                if (_started && !_stopped) return;
                _stopped = false;
                _started = true;
            }
            RequestRefreshAsync();
        }

        /// <summary>Called by a window when its media UI becomes visible.</summary>
        public void Acquire()
        {
            Start();
            _activeViews++;
            SnapCurrentPositionToNow();
            if (_activeViews == 1)
            {
                _uiPollDivider = 0;
                _uiTimer.Start();
            }
            RequestRefreshAsync();
        }

        /// <summary>Called by a window when its media UI is hidden.</summary>
        public void Release()
        {
            if (_activeViews > 0) _activeViews--;
            if (_activeViews == 0)
            {
                _isScrubbing = false;
                _uiTimer.Stop();
            }
        }

        public void Stop()
        {
            lock (_smtcLock)
            {
                _stopped = true;
                _started = false;
                _activeViews = 0;
                _isScrubbing = false;
                UnbindSessionEventsLocked();
                UnbindManagerEventsLocked();
                _smtcManager = null;
            }
            if (_uiTimer != null) _uiTimer.Stop();
        }

        public void SetScrubbing(bool scrubbing)
        {
            _isScrubbing = scrubbing;
            if (!scrubbing)
            {
                SnapCurrentPositionToNow();
            }
        }

        /// <summary>
        /// Pure deterministic timeline extrapolator for Windows SMTC TimelineProperties.
        /// Computes normalized offset from StartTime + (nowUtc - lastUpdatedUtc) * playbackRate when playing.
        /// </summary>
        public static double ComputeExtrapolatedPositionSeconds(
            long startTicks,
            long endTicks,
            long rawPositionTicks,
            DateTime lastUpdatedUtc,
            DateTime nowUtc,
            double playbackRate,
            bool isPlaying,
            out double durationSeconds,
            out bool hasValidDuration)
        {
            long durTicks = endTicks - startTicks;
            hasValidDuration = (durTicks > 0L && durTicks <= TimeSpan.TicksPerDay * 7L);
            durationSeconds = hasValidDuration ? ((double)durTicks / (double)TimeSpan.TicksPerSecond) : 0.0;

            long relTicks = rawPositionTicks - startTicks;
            double basePosSec = relTicks > 0L ? ((double)relTicks / (double)TimeSpan.TicksPerSecond) : 0.0;
            double estimated = basePosSec;

            if (isPlaying)
            {
                double rate = playbackRate;
                if (double.IsNaN(rate) || double.IsInfinity(rate) || rate <= 0.0)
                {
                    rate = 1.0;
                }
                else if (rate > 8.0)
                {
                    rate = 8.0;
                }

                if (lastUpdatedUtc.Kind != DateTimeKind.Utc)
                {
                    lastUpdatedUtc = lastUpdatedUtc.ToUniversalTime();
                }
                if (nowUtc.Kind != DateTimeKind.Utc)
                {
                    nowUtc = nowUtc.ToUniversalTime();
                }

                bool validUpdated = (lastUpdatedUtc.Year >= 2000 &&
                                     lastUpdatedUtc <= nowUtc.AddSeconds(5.0) &&
                                     (nowUtc - lastUpdatedUtc).TotalHours <= 12.0);
                if (validUpdated)
                {
                    double elapsedSec = (nowUtc - lastUpdatedUtc).TotalSeconds;
                    if (elapsedSec > 0.0)
                    {
                        estimated = basePosSec + elapsedSec * rate;
                    }
                }
            }

            if (estimated < 0.0) estimated = 0.0;
            if (hasValidDuration && estimated > durationSeconds)
            {
                estimated = durationSeconds;
            }
            return estimated;
        }

        public static string FormatTime(double seconds, bool negativePrefix)
        {
            if (double.IsNaN(seconds) || double.IsInfinity(seconds) || seconds < 0.0) seconds = 0.0;
            int totalSec = (int)Math.Floor(seconds + 0.0001);
            int hours = totalSec / 3600;
            int mins = (totalSec % 3600) / 60;
            int secs = totalSec % 60;
            string prefix = negativePrefix ? "-" : "";
            if (hours > 0)
            {
                return string.Format("{0}{1}:{2:D2}:{3:D2}", prefix, hours, mins, secs);
            }
            return string.Format("{0}{1:D2}:{2:D2}", prefix, mins, secs);
        }

        private void OnUiTimerTick(object sender, EventArgs e)
        {
            if (_stopped || _activeViews <= 0)
            {
                _uiTimer.Stop();
                return;
            }

            if (!_isScrubbing && CurrentInfo != null && CurrentInfo.HasActiveMedia && CurrentInfo.IsPlaying)
            {
                double livePos = ComputeLiveMonotonicPosition();
                double oldExact = CurrentInfo.PositionExactSeconds;
                int newSec = (int)Math.Floor(livePos);
                if (newSec != CurrentInfo.PositionSeconds || Math.Abs(livePos - oldExact) >= 0.2)
                {
                    CurrentInfo.PositionExactSeconds = livePos;
                    CurrentInfo.PositionSeconds = newSec;
                    RaiseMediaUpdated();
                }
            }

            // Safety net: every ~5 seconds while a media card is visible, re-read in-process SMTC state
            // in case a third-party app updates position or status without emitting TimelinePropertiesChanged.
            _uiPollDivider++;
            if (_uiPollDivider >= 20)
            {
                _uiPollDivider = 0;
                RequestRefreshAsync();
            }
        }

        private double ComputeLiveMonotonicPosition()
        {
            long nowMono = _monoClock.ElapsedMilliseconds;
            if (_pendingSeekUntilMonoMs > 0L && nowMono < _pendingSeekUntilMonoMs && _pendingSeekTargetSec >= 0.0)
            {
                return ClampPosition(_pendingSeekTargetSec, CurrentInfo);
            }

            double rate = CurrentInfo != null ? CurrentInfo.PlaybackRate : 1.0;
            if (double.IsNaN(rate) || double.IsInfinity(rate) || rate <= 0.0) rate = 1.0;

            double deltaSec = 0.0;
            if (CurrentInfo != null && CurrentInfo.IsPlaying && _anchorMonoMs > 0L)
            {
                deltaSec = Math.Max(0.0, (nowMono - _anchorMonoMs) / 1000.0) * rate;
            }
            return ClampPosition(_anchorPositionSec + deltaSec, CurrentInfo);
        }

        private void SnapCurrentPositionToNow()
        {
            if (CurrentInfo == null || !CurrentInfo.HasActiveMedia) return;
            double live = ComputeLiveMonotonicPosition();
            CurrentInfo.PositionExactSeconds = live;
            CurrentInfo.PositionSeconds = (int)Math.Floor(live);
        }

        private static double ClampPosition(double sec, NowPlayingInfo info)
        {
            if (sec < 0.0) sec = 0.0;
            if (info != null && info.HasValidDuration && info.DurationExactSeconds > 0.0 && sec > info.DurationExactSeconds)
            {
                sec = info.DurationExactSeconds;
            }
            return sec;
        }

        private void RaiseMediaUpdated()
        {
            Action handler = MediaUpdated;
            if (handler != null) handler();
        }

        public void QueryMediaStateAsync()
        {
            Start();
            RequestRefreshAsync();
        }

        private void RequestRefreshAsync()
        {
            if (_stopped) return;
            Interlocked.Exchange(ref _refreshPending, 1);
            if (Interlocked.CompareExchange(ref _refreshRunning, 1, 0) != 0) return;

            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    while (!_stopped && Interlocked.Exchange(ref _refreshPending, 0) == 1)
                    {
                        RefreshFromWinRtOrFallback();
                    }
                }
                catch { }
                finally
                {
                    Interlocked.Exchange(ref _refreshRunning, 0);
                    if (!_stopped && Interlocked.CompareExchange(ref _refreshPending, 0, 0) == 1)
                    {
                        RequestRefreshAsync();
                    }
                }
            });
        }

        private void RefreshFromWinRtOrFallback()
        {
            EnsureWinRtMetadataResolved();
            if (!_winRtAvailable)
            {
                FallbackScanProcessTitles();
                return;
            }

            try
            {
                object mgr = EnsureSmtcManager();
                if (mgr == null)
                {
                    FallbackScanProcessTitles();
                    return;
                }

                IList sessionList = ReadSessionList(mgr);
                object defaultCur = null;
                try { defaultCur = _mgrType.GetMethod("GetCurrentSession").Invoke(mgr, null); } catch { }

                if (sessionList == null || sessionList.Count == 0)
                {
                    lock (_smtcLock)
                    {
                        UnbindSessionEventsLocked();
                        _preferredSourceAppId = "";
                    }
                    FallbackScanProcessTitles();
                    return;
                }

                // Build lightweight session summaries + locate active session
                List<NowPlayingSessionItem> summaries = new List<NowPlayingSessionItem>(sessionList.Count);
                object selectedSession = null;
                int selectedIdx = 0;

                string preferredId;
                lock (_smtcLock) { preferredId = _preferredSourceAppId; }

                // Pass 1: honor preferred session ID if still present
                if (!string.IsNullOrEmpty(preferredId))
                {
                    for (int i = 0; i < sessionList.Count; i++)
                    {
                        object s = sessionList[i];
                        string appId = SafeGetStringProperty(s, _sessionType, "SourceAppUserModelId");
                        if (string.Equals(appId, preferredId, StringComparison.OrdinalIgnoreCase))
                        {
                            selectedSession = s;
                            selectedIdx = i;
                            break;
                        }
                    }
                    if (selectedSession == null)
                    {
                        lock (_smtcLock) { _preferredSourceAppId = ""; }
                    }
                }

                // Pass 2: match GetCurrentSession()
                if (selectedSession == null && defaultCur != null)
                {
                    for (int i = 0; i < sessionList.Count; i++)
                    {
                        if (object.Equals(sessionList[i], defaultCur))
                        {
                            selectedSession = sessionList[i];
                            selectedIdx = i;
                            break;
                        }
                    }
                    if (selectedSession == null)
                    {
                        selectedSession = defaultCur;
                    }
                }

                // Pass 3: fall back to first session (preferring one currently Playing)
                if (selectedSession == null)
                {
                    for (int i = 0; i < sessionList.Count; i++)
                    {
                        object pbProbe = SafeInvokeMethod(sessionList[i], _sessionType, "GetPlaybackInfo");
                        string stProbe = SafeGetEnumString(pbProbe, _playbackInfoType, "PlaybackStatus");
                        if (string.Equals(stProbe, "Playing", StringComparison.OrdinalIgnoreCase))
                        {
                            selectedSession = sessionList[i];
                            selectedIdx = i;
                            break;
                        }
                    }
                    if (selectedSession == null && sessionList.Count > 0)
                    {
                        selectedSession = sessionList[0];
                        selectedIdx = 0;
                    }
                }

                // Build session list entries (skip calling slow media props when only 1 session? Still fast via WinRT ~1ms)
                for (int i = 0; i < sessionList.Count; i++)
                {
                    object s = sessionList[i];
                    string sAppId = SafeGetStringProperty(s, _sessionType, "SourceAppUserModelId");
                    object pbS = SafeInvokeMethod(s, _sessionType, "GetPlaybackInfo");
                    string stS = SafeGetEnumString(pbS, _playbackInfoType, "PlaybackStatus");
                    bool sPlaying = string.Equals(stS, "Playing", StringComparison.OrdinalIgnoreCase);

                    string sTitle = "";
                    string sArtist = "";
                    try
                    {
                        object mpOpS = _sessionType.GetMethod("TryGetMediaPropertiesAsync").Invoke(s, null);
                        object mpS = AwaitWinRt(mpOpS, _mediaPropsType, 1200);
                        if (mpS != null)
                        {
                            sTitle = CleanField(SafeGetStringProperty(mpS, _mediaPropsType, "Title"));
                            sArtist = CleanField(SafeGetStringProperty(mpS, _mediaPropsType, "Artist"));
                        }
                    }
                    catch { }

                    summaries.Add(new NowPlayingSessionItem
                    {
                        SourceAppId = sAppId,
                        SourceApp = FormatSourceAppName(sAppId),
                        Title = sTitle,
                        Artist = sArtist,
                        IsPlaying = sPlaying,
                        IsSelected = (i == selectedIdx)
                    });
                }

                lock (_smtcLock)
                {
                    EnsureBoundSessionEventsLocked(selectedSession);
                }

                ApplyWinRtSessionSnapshot(selectedSession, selectedIdx, summaries);
            }
            catch
            {
                // Reset WinRT manager if RPC server died (e.g. ShellHost restart)
                lock (_smtcLock)
                {
                    UnbindSessionEventsLocked();
                    UnbindManagerEventsLocked();
                    _smtcManager = null;
                }
                FallbackScanProcessTitles();
            }
        }

        private void ApplyWinRtSessionSnapshot(object session, int sessionIdx, List<NowPlayingSessionItem> summaries)
        {
            if (session == null)
            {
                FallbackScanProcessTitles();
                return;
            }

            string appId = SafeGetStringProperty(session, _sessionType, "SourceAppUserModelId");
            string sourceApp = FormatSourceAppName(appId);

            object mp = null;
            try
            {
                object mpOp = _sessionType.GetMethod("TryGetMediaPropertiesAsync").Invoke(session, null);
                mp = AwaitWinRt(mpOp, _mediaPropsType, 2000);
            }
            catch { }

            if (mp == null)
            {
                FallbackScanProcessTitles();
                return;
            }

            string title = CleanField(SafeGetStringProperty(mp, _mediaPropsType, "Title"));
            string artist = CleanField(SafeGetStringProperty(mp, _mediaPropsType, "Artist"));
            string album = CleanField(SafeGetStringProperty(mp, _mediaPropsType, "AlbumTitle"));

            object pb = SafeInvokeMethod(session, _sessionType, "GetPlaybackInfo");
            object tl = SafeInvokeMethod(session, _sessionType, "GetTimelineProperties");

            string statusStr = SafeGetEnumString(pb, _playbackInfoType, "PlaybackStatus");
            bool isPlaying = string.Equals(statusStr, "Playing", StringComparison.OrdinalIgnoreCase);
            bool isPausedOrStopped = string.Equals(statusStr, "Paused", StringComparison.OrdinalIgnoreCase) ||
                                     string.Equals(statusStr, "Stopped", StringComparison.OrdinalIgnoreCase);

            double playbackRate = SafeGetNullableDouble(pb, _playbackInfoType, "PlaybackRate", 1.0);
            if (double.IsNaN(playbackRate) || double.IsInfinity(playbackRate) || playbackRate <= 0.0)
            {
                playbackRate = 1.0;
            }

            bool isShuffle = SafeGetNullableBool(pb, _playbackInfoType, "IsShuffleActive", false);
            MediaRepeatMode repeatMode = ParseRepeatMode(SafeGetNullableEnumString(pb, _playbackInfoType, "AutoRepeatMode"));

            bool canSeek = false;
            bool canNext = true;
            bool canPrev = true;
            bool canShuffle = false;
            bool canRepeat = false;
            try
            {
                object ctrl = pb != null ? _playbackInfoType.GetProperty("Controls").GetValue(pb, null) : null;
                if (ctrl != null)
                {
                    canSeek = SafeGetBoolProperty(ctrl, _controlsType, "IsPlaybackPositionEnabled", false);
                    canNext = SafeGetBoolProperty(ctrl, _controlsType, "IsNextEnabled", true);
                    canPrev = SafeGetBoolProperty(ctrl, _controlsType, "IsPreviousEnabled", true);
                    canShuffle = SafeGetBoolProperty(ctrl, _controlsType, "IsShuffleEnabled", false);
                    canRepeat = SafeGetBoolProperty(ctrl, _controlsType, "IsRepeatEnabled", false);
                }
            }
            catch { }

            long startTicks = 0L;
            long endTicks = 0L;
            long rawPosTicks = 0L;
            long minSeekTicks = 0L;
            long maxSeekTicks = 0L;
            DateTime lastUpdatedUtc = DateTime.MinValue;
            try
            {
                if (tl != null)
                {
                    startTicks = SafeGetTimeSpanTicks(tl, _timelinePropsType, "StartTime");
                    endTicks = SafeGetTimeSpanTicks(tl, _timelinePropsType, "EndTime");
                    rawPosTicks = SafeGetTimeSpanTicks(tl, _timelinePropsType, "Position");
                    minSeekTicks = SafeGetTimeSpanTicks(tl, _timelinePropsType, "MinSeekTime");
                    maxSeekTicks = SafeGetTimeSpanTicks(tl, _timelinePropsType, "MaxSeekTime");
                    lastUpdatedUtc = SafeGetDateTimeOffsetUtc(tl, _timelinePropsType, "LastUpdatedTime");
                }
            }
            catch { }

            if (string.IsNullOrEmpty(title) && isPausedOrStopped && string.IsNullOrEmpty(artist))
            {
                // Empty closed-like session with no metadata
                DispatchNoMedia();
                return;
            }

            string trackKey = string.Format("{0}|{1}|{2}|{3}", appId, title, artist, album);

            // Decode artwork + extract accent color only when needed
            ImageSource cover = _cachedCover;
            Color accentColor = _cachedAccent;
            bool hasCustomAccent = _cachedHasCustomAccent;

            bool needArtRefresh = !string.Equals(trackKey, _cachedArtTrackKey, StringComparison.Ordinal) || _cachedCover == null;
            if (needArtRefresh)
            {
                try
                {
                    object thumbRef = _mediaPropsType.GetProperty("Thumbnail").GetValue(mp, null);
                    if (thumbRef != null)
                    {
                        byte[] imgBytes = ReadThumbnailBytes(thumbRef);
                        if (imgBytes != null && imgBytes.Length > 0)
                        {
                            int hash = ComputeQuickHash(imgBytes);
                            if (!string.Equals(trackKey, _cachedArtTrackKey, StringComparison.Ordinal) ||
                                imgBytes.Length != _cachedArtByteLen ||
                                hash != _cachedArtHash ||
                                _cachedCover == null)
                            {
                                BitmapImage bmp = DecodeFrozenArtwork(imgBytes);
                                if (bmp != null)
                                {
                                    bool extractedCustom;
                                    Color extracted = ExtractAccentColor(bmp, out extractedCustom);
                                    cover = bmp;
                                    accentColor = extracted;
                                    hasCustomAccent = extractedCustom;

                                    _cachedArtTrackKey = trackKey;
                                    _cachedArtByteLen = imgBytes.Length;
                                    _cachedArtHash = hash;
                                    _cachedCover = bmp;
                                    _cachedAccent = extracted;
                                    _cachedHasCustomAccent = extractedCustom;
                                }
                            }
                        }
                        else
                        {
                            cover = null;
                            accentColor = DefaultAccentColor;
                            hasCustomAccent = false;
                            _cachedArtTrackKey = trackKey;
                            _cachedArtByteLen = 0;
                            _cachedArtHash = 0;
                            _cachedCover = null;
                            _cachedAccent = DefaultAccentColor;
                            _cachedHasCustomAccent = false;
                        }
                    }
                    else
                    {
                        cover = null;
                        accentColor = DefaultAccentColor;
                        hasCustomAccent = false;
                        _cachedArtTrackKey = trackKey;
                        _cachedArtByteLen = 0;
                        _cachedArtHash = 0;
                        _cachedCover = null;
                        _cachedAccent = DefaultAccentColor;
                        _cachedHasCustomAccent = false;
                    }
                }
                catch { }
            }

            // Capture timeline extrapolation on background thread near read time
            DateTime nowUtc = DateTime.UtcNow;
            long nowMono = _monoClock.ElapsedMilliseconds;
            double durSec;
            bool hasValidDur;
            double estPosSec = ComputeExtrapolatedPositionSeconds(
                startTicks, endTicks, rawPosTicks, lastUpdatedUtc, nowUtc, playbackRate, isPlaying,
                out durSec, out hasValidDur);

            bool isLive = (!hasValidDur && (rawPosTicks > 0L || isPlaying) && !canSeek);
            if (!hasValidDur && maxSeekTicks > minSeekTicks)
            {
                long seekSpan = maxSeekTicks - minSeekTicks;
                if (seekSpan > 0L && seekSpan <= TimeSpan.TicksPerDay * 7L)
                {
                    hasValidDur = true;
                    durSec = (double)seekSpan / (double)TimeSpan.TicksPerSecond;
                    isLive = false;
                }
            }

            Application app = Application.Current;
            Dispatcher disp = app != null ? app.Dispatcher : null;
            if (disp == null || disp.HasShutdownStarted) return;

            disp.BeginInvoke(new Action(delegate
            {
                bool trackChanged = !string.Equals(trackKey, _lastTrackKey, StringComparison.Ordinal);
                bool timelineInputsUnchanged = !trackChanged &&
                    rawPosTicks == _lastRawPosTicks &&
                    startTicks == _lastRawStartTicks &&
                    endTicks == _lastRawEndTicks &&
                    lastUpdatedUtc == _lastRawUpdatedUtc;

                if (trackChanged)
                {
                    _lastTrackKey = trackKey;
                    _pendingSeekUntilMonoMs = 0L;
                    _pendingSeekTargetSec = -1.0;

                    // Track-change stale timeline guard: if metadata switched before provider reset Position
                    if (hasValidDur && durSec > 5.0 && estPosSec >= durSec - 2.0 &&
                        (lastUpdatedUtc.Year < 2000 || (nowUtc - lastUpdatedUtc).TotalSeconds > 1.5))
                    {
                        estPosSec = 0.0;
                        ScheduleDelayedReSync(350);
                    }
                }

                long uiNowMono = _monoClock.ElapsedMilliseconds;
                bool inOptimisticSeek = (_pendingSeekUntilMonoMs > 0L && uiNowMono < _pendingSeekUntilMonoMs && _pendingSeekTargetSec >= 0.0);

                double chosenPos = estPosSec;
                if (inOptimisticSeek)
                {
                    if (!timelineInputsUnchanged && Math.Abs(estPosSec - _pendingSeekTargetSec) <= 2.0)
                    {
                        // Provider caught up to our seek target
                        _pendingSeekUntilMonoMs = 0L;
                        _pendingSeekTargetSec = -1.0;
                    }
                    else
                    {
                        chosenPos = _pendingSeekTargetSec;
                    }
                }
                else if (timelineInputsUnchanged && !isPlaying && _lastPlaying)
                {
                    // Provider flipped Playing -> Paused before flushing updated TimelineProperties:
                    // preserve the exact freeze position instead of snapping back to the old snapshot!
                    chosenPos = ComputeLiveMonotonicPosition();
                }
                else if (timelineInputsUnchanged && isPlaying && lastUpdatedUtc.Year < 2000)
                {
                    // Provider has no valid LastUpdatedTime snapshot: preserve running monotonic clock
                    chosenPos = ComputeLiveMonotonicPosition();
                }

                // Compensate dispatch delay while playing
                double dispatchDelaySec = Math.Max(0.0, (uiNowMono - nowMono) / 1000.0);
                if (isPlaying && !inOptimisticSeek && !isLive)
                {
                    chosenPos += dispatchDelaySec * playbackRate;
                }
                if (hasValidDur && chosenPos > durSec) chosenPos = durSec;
                if (chosenPos < 0.0) chosenPos = 0.0;

                _lastRawPosTicks = rawPosTicks;
                _lastRawStartTicks = startTicks;
                _lastRawEndTicks = endTicks;
                _lastRawUpdatedUtc = lastUpdatedUtc;
                _lastPlaying = isPlaying;

                _anchorPositionSec = chosenPos;
                _anchorMonoMs = uiNowMono;

                CurrentInfo.HasActiveMedia = true;
                CurrentInfo.Title = string.IsNullOrEmpty(title) ? "Аудиотрек" : title;
                CurrentInfo.Artist = string.IsNullOrEmpty(artist) ? sourceApp : artist;
                CurrentInfo.Album = album;
                CurrentInfo.SourceApp = sourceApp;
                CurrentInfo.SourceAppId = appId;
                CurrentInfo.CoverImage = cover;
                CurrentInfo.AccentColor = accentColor;
                CurrentInfo.HasCustomAccent = hasCustomAccent;
                CurrentInfo.IsPlaying = isPlaying;
                CurrentInfo.PlaybackRate = playbackRate;
                CurrentInfo.StartTimeTicks = startTicks;
                CurrentInfo.EndTimeTicks = endTicks;
                CurrentInfo.MinSeekTimeTicks = minSeekTicks;
                CurrentInfo.MaxSeekTimeTicks = maxSeekTicks;
                CurrentInfo.HasValidDuration = hasValidDur;
                CurrentInfo.IsLiveStream = isLive;
                CurrentInfo.DurationExactSeconds = hasValidDur ? durSec : 0.0;
                CurrentInfo.DurationSeconds = hasValidDur ? (int)Math.Round(durSec) : 0;
                CurrentInfo.PositionExactSeconds = _isScrubbing ? CurrentInfo.PositionExactSeconds : chosenPos;
                CurrentInfo.PositionSeconds = (int)Math.Floor(CurrentInfo.PositionExactSeconds);
                CurrentInfo.CanSeek = canSeek && hasValidDur;
                CurrentInfo.CanNext = canNext;
                CurrentInfo.CanPrevious = canPrev;
                CurrentInfo.CanShuffle = canShuffle;
                CurrentInfo.CanRepeat = canRepeat;
                CurrentInfo.IsShuffleActive = isShuffle;
                CurrentInfo.RepeatMode = repeatMode;
                CurrentInfo.SessionIndex = sessionIdx;
                CurrentInfo.SessionCount = summaries != null ? summaries.Count : 1;
                CurrentInfo.Sessions = summaries ?? new List<NowPlayingSessionItem>();

                if (_activeViews > 0 && isPlaying && !_uiTimer.IsEnabled)
                {
                    _uiTimer.Start();
                }

                RaiseMediaUpdated();
            }));
        }

        private void ScheduleDelayedReSync(int delayMs)
        {
            ThreadPool.QueueUserWorkItem(delegate
            {
                Thread.Sleep(delayMs);
                if (!_stopped) RequestRefreshAsync();
            });
        }

        private void DispatchNoMedia()
        {
            _cachedArtTrackKey = "";
            _cachedArtByteLen = 0;
            _cachedArtHash = 0;
            _cachedCover = null;
            _cachedAccent = DefaultAccentColor;
            _cachedHasCustomAccent = false;

            Application app = Application.Current;
            Dispatcher disp = app != null ? app.Dispatcher : null;
            if (disp == null || disp.HasShutdownStarted) return;

            disp.BeginInvoke(new Action(delegate
            {
                bool changed = CurrentInfo.HasActiveMedia || CurrentInfo.IsPlaying;
                _lastTrackKey = "";
                _lastRawPosTicks = -1;
                _lastRawUpdatedUtc = DateTime.MinValue;
                _lastPlaying = false;
                _anchorPositionSec = 0.0;
                _anchorMonoMs = 0L;
                _pendingSeekUntilMonoMs = 0L;
                _pendingSeekTargetSec = -1.0;

                CurrentInfo.HasActiveMedia = false;
                CurrentInfo.IsPlaying = false;
                CurrentInfo.Title = "Музыка не играет";
                CurrentInfo.Artist = "Запустите Яндекс Музыку или плеер";
                CurrentInfo.Album = "";
                CurrentInfo.SourceApp = "Аудио";
                CurrentInfo.SourceAppId = "";
                CurrentInfo.CoverImage = null;
                CurrentInfo.AccentColor = DefaultAccentColor;
                CurrentInfo.HasCustomAccent = false;
                CurrentInfo.PositionExactSeconds = 0.0;
                CurrentInfo.DurationExactSeconds = 0.0;
                CurrentInfo.PositionSeconds = 0;
                CurrentInfo.DurationSeconds = 0;
                CurrentInfo.StartTimeTicks = 0L;
                CurrentInfo.EndTimeTicks = 0L;
                CurrentInfo.MinSeekTimeTicks = 0L;
                CurrentInfo.MaxSeekTimeTicks = 0L;
                CurrentInfo.HasValidDuration = false;
                CurrentInfo.IsLiveStream = false;
                CurrentInfo.CanSeek = false;
                CurrentInfo.CanNext = false;
                CurrentInfo.CanPrevious = false;
                CurrentInfo.CanShuffle = false;
                CurrentInfo.CanRepeat = false;
                CurrentInfo.IsShuffleActive = false;
                CurrentInfo.RepeatMode = MediaRepeatMode.None;
                CurrentInfo.SessionIndex = 0;
                CurrentInfo.SessionCount = 0;
                CurrentInfo.Sessions = new List<NowPlayingSessionItem>();

                if (changed) RaiseMediaUpdated();
            }));
        }

        // =====================================================================
        // TRANSPORT CONTROLS, SEEKING, SHUFFLE/REPEAT & SESSION SWITCHING
        // =====================================================================

        public void PlayPause()
        {
            if (CurrentInfo.IsPlaying) Pause();
            else Play();
        }

        public void Play()
        {
            if (CurrentInfo == null || !CurrentInfo.HasActiveMedia)
            {
                NativeMethods.SelfKey(0xB3, 0);
                NativeMethods.SelfKey(0xB3, 2);
                ScheduleDelayedReSync(250);
                return;
            }

            SnapCurrentPositionToNow();
            _anchorPositionSec = CurrentInfo.PositionExactSeconds;
            _anchorMonoMs = _monoClock.ElapsedMilliseconds;
            CurrentInfo.IsPlaying = true;
            _lastPlaying = true;
            if (_activeViews > 0 && !_uiTimer.IsEnabled) _uiTimer.Start();
            RaiseMediaUpdated();

            InvokeSessionCommandAsync("TryPlayAsync", null, typeof(bool), true);
        }

        public void Pause()
        {
            if (CurrentInfo == null || !CurrentInfo.HasActiveMedia)
            {
                NativeMethods.SelfKey(0xB3, 0);
                NativeMethods.SelfKey(0xB3, 2);
                ScheduleDelayedReSync(250);
                return;
            }

            SnapCurrentPositionToNow();
            _anchorPositionSec = CurrentInfo.PositionExactSeconds;
            _anchorMonoMs = _monoClock.ElapsedMilliseconds;
            CurrentInfo.IsPlaying = false;
            _lastPlaying = false;
            RaiseMediaUpdated();

            InvokeSessionCommandAsync("TryPauseAsync", null, typeof(bool), false);
        }

        public void NextTrack()
        {
            if (CurrentInfo != null)
            {
                _anchorPositionSec = 0.0;
                _anchorMonoMs = _monoClock.ElapsedMilliseconds;
                _pendingSeekUntilMonoMs = 0L;
                CurrentInfo.PositionExactSeconds = 0.0;
                CurrentInfo.PositionSeconds = 0;
                RaiseMediaUpdated();
            }

            if (CurrentInfo == null || !CurrentInfo.HasActiveMedia)
            {
                NativeMethods.SelfKey(0xB0, 0);
                NativeMethods.SelfKey(0xB0, 2);
                ScheduleDelayedReSync(250);
                return;
            }

            InvokeSessionCommandAsync("TrySkipNextAsync", null, typeof(bool), true);
        }

        public void PreviousTrack()
        {
            if (CurrentInfo != null)
            {
                _anchorPositionSec = 0.0;
                _anchorMonoMs = _monoClock.ElapsedMilliseconds;
                _pendingSeekUntilMonoMs = 0L;
                CurrentInfo.PositionExactSeconds = 0.0;
                CurrentInfo.PositionSeconds = 0;
                RaiseMediaUpdated();
            }

            if (CurrentInfo == null || !CurrentInfo.HasActiveMedia)
            {
                NativeMethods.SelfKey(0xB1, 0);
                NativeMethods.SelfKey(0xB1, 2);
                ScheduleDelayedReSync(250);
                return;
            }

            InvokeSessionCommandAsync("TrySkipPreviousAsync", null, typeof(bool), true);
        }

        public void SeekToSeconds(double relSeconds)
        {
            if (CurrentInfo == null || !CurrentInfo.HasActiveMedia || !CurrentInfo.HasValidDuration) return;

            double clamped = Math.Max(0.0, Math.Min(CurrentInfo.DurationExactSeconds, relSeconds));
            long baseStart = CurrentInfo.StartTimeTicks;
            long targetTicks = baseStart + (long)Math.Round(clamped * (double)TimeSpan.TicksPerSecond);

            if (CurrentInfo.MaxSeekTimeTicks > CurrentInfo.MinSeekTimeTicks)
            {
                if (targetTicks < CurrentInfo.MinSeekTimeTicks) targetTicks = CurrentInfo.MinSeekTimeTicks;
                if (targetTicks > CurrentInfo.MaxSeekTimeTicks) targetTicks = CurrentInfo.MaxSeekTimeTicks;
                clamped = Math.Max(0.0, (double)(targetTicks - baseStart) / (double)TimeSpan.TicksPerSecond);
            }
            else if (CurrentInfo.EndTimeTicks > CurrentInfo.StartTimeTicks)
            {
                if (targetTicks < CurrentInfo.StartTimeTicks) targetTicks = CurrentInfo.StartTimeTicks;
                if (targetTicks > CurrentInfo.EndTimeTicks) targetTicks = CurrentInfo.EndTimeTicks;
            }

            _pendingSeekTargetSec = clamped;
            _pendingSeekUntilMonoMs = _monoClock.ElapsedMilliseconds + 1200L;
            _anchorPositionSec = clamped;
            _anchorMonoMs = _monoClock.ElapsedMilliseconds;
            CurrentInfo.PositionExactSeconds = clamped;
            CurrentInfo.PositionSeconds = (int)Math.Floor(clamped);
            RaiseMediaUpdated();

            InvokeSessionCommandAsync("TryChangePlaybackPositionAsync", new object[] { targetTicks }, typeof(bool), false);
        }

        public void SeekRelative(double deltaSeconds)
        {
            if (CurrentInfo == null || !CurrentInfo.HasActiveMedia || !CurrentInfo.HasValidDuration) return;
            double cur = ComputeLiveMonotonicPosition();
            SeekToSeconds(cur + deltaSeconds);
        }

        public void ToggleShuffle()
        {
            if (CurrentInfo == null || !CurrentInfo.HasActiveMedia || !CurrentInfo.CanShuffle) return;
            bool nextVal = !CurrentInfo.IsShuffleActive;
            CurrentInfo.IsShuffleActive = nextVal;
            RaiseMediaUpdated();
            InvokeSessionCommandAsync("TryChangeShuffleActiveAsync", new object[] { nextVal }, typeof(bool), false);
        }

        public void CycleRepeatMode()
        {
            if (CurrentInfo == null || !CurrentInfo.HasActiveMedia || !CurrentInfo.CanRepeat || _repeatEnumType == null) return;
            MediaRepeatMode next = MediaRepeatMode.None;
            if (CurrentInfo.RepeatMode == MediaRepeatMode.None) next = MediaRepeatMode.List;
            else if (CurrentInfo.RepeatMode == MediaRepeatMode.List) next = MediaRepeatMode.Track;
            else next = MediaRepeatMode.None;

            CurrentInfo.RepeatMode = next;
            RaiseMediaUpdated();

            try
            {
                object winRtEnum = Enum.Parse(_repeatEnumType, next.ToString());
                InvokeSessionCommandAsync("TryChangeAutoRepeatModeAsync", new object[] { winRtEnum }, typeof(bool), false);
            }
            catch { }
        }

        public void SwitchSession(int delta)
        {
            if (CurrentInfo == null || CurrentInfo.Sessions == null || CurrentInfo.Sessions.Count <= 1) return;
            int count = CurrentInfo.Sessions.Count;
            int nextIdx = (CurrentInfo.SessionIndex + delta) % count;
            if (nextIdx < 0) nextIdx += count;
            string nextId = CurrentInfo.Sessions[nextIdx].SourceAppId;
            SelectSessionById(nextId);
        }

        public void SelectSessionById(string sourceAppId)
        {
            if (string.IsNullOrEmpty(sourceAppId)) return;
            lock (_smtcLock)
            {
                _preferredSourceAppId = sourceAppId;
            }
            _lastTrackKey = "";
            RequestRefreshAsync();
        }

        public void ActivateSourceApp()
        {
            try
            {
                string appId = CurrentInfo != null ? CurrentInfo.SourceAppId : "";
                string friendly = CurrentInfo != null ? CurrentInfo.SourceApp : "";
                List<string> candidates = BuildProcessCandidates(appId, friendly);
                if (candidates.Count == 0) return;

                IntPtr matched = IntPtr.Zero;
                IntPtr fallback = IntPtr.Zero;
                NativeMethods.EnumWindows(delegate(IntPtr hWnd, IntPtr lParam)
                {
                    try
                    {
                        if (!NativeMethods.IsWindowVisible(hWnd) && !NativeMethods.IsIconic(hWnd)) return true;
                        uint pid = 0;
                        NativeMethods.GetWindowThreadProcessId(hWnd, out pid);
                        if (pid == 0) return true;
                        string procName = NativeMethods.GetProcessNameSafe(pid);
                        if (string.IsNullOrEmpty(procName)) return true;

                        bool nameMatch = false;
                        for (int i = 0; i < candidates.Count; i++)
                        {
                            string cand = candidates[i];
                            if (string.Equals(procName, cand, StringComparison.OrdinalIgnoreCase) ||
                                procName.IndexOf(cand, StringComparison.OrdinalIgnoreCase) >= 0)
                            {
                                nameMatch = true;
                                break;
                            }
                        }
                        if (!nameMatch) return true;

                        StringBuilder titleSb = new StringBuilder(16);
                        int len = NativeMethods.GetWindowText(hWnd, titleSb, titleSb.Capacity);
                        if (len > 0)
                        {
                            matched = hWnd;
                            return false;
                        }
                        if (fallback == IntPtr.Zero) fallback = hWnd;
                    }
                    catch { }
                    return true;
                }, IntPtr.Zero);

                IntPtr target = matched != IntPtr.Zero ? matched : fallback;
                if (target != IntPtr.Zero)
                {
                    NativeMethods.ForceForegroundWindow(target);
                }
            }
            catch { }
        }

        private static List<string> BuildProcessCandidates(string appId, string friendly)
        {
            List<string> list = new List<string>();
            string lower = (appId ?? "").ToLowerInvariant();
            if (lower.Contains("yandex.desktop.music") || lower.Contains("yandexmusic") || lower.Contains("музык"))
            {
                list.Add("Яндекс Музыка");
                list.Add("YandexMusic");
                list.Add("Yandex.Music");
            }
            else if (lower.Contains("chrome")) { list.Add("chrome"); }
            else if (lower.Contains("msedge") || lower.Contains("edge")) { list.Add("msedge"); }
            else if (lower.Contains("spotify")) { list.Add("Spotify"); }
            else if (lower.Contains("firefox")) { list.Add("firefox"); }
            else if (lower.Contains("brave")) { list.Add("brave"); }
            else if (lower.Contains("opera")) { list.Add("opera"); }
            else if (lower.Contains("telegram")) { list.Add("Telegram"); list.Add("iMe"); }
            else if (lower.Contains("ime")) { list.Add("iMe"); list.Add("Telegram"); }
            else if (lower.Contains("vlc")) { list.Add("vlc"); }
            else if (lower.Contains("aimp")) { list.Add("AIMP"); }
            else if (lower.Contains("foobar2000")) { list.Add("foobar2000"); }
            else if (lower.Contains("mpc-hc")) { list.Add("mpc-hc64"); list.Add("mpc-hc"); }
            else if (lower.Contains("potplayer")) { list.Add("PotPlayerMini64"); list.Add("PotPlayer"); }

            if (!string.IsNullOrEmpty(appId))
            {
                string trimmed = appId.Trim();
                int bang = trimmed.IndexOf('!');
                if (bang > 0) trimmed = trimmed.Substring(0, bang);
                if (trimmed.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                {
                    trimmed = trimmed.Substring(0, trimmed.Length - 4);
                }
                if (!string.IsNullOrEmpty(trimmed) && !list.Contains(trimmed))
                {
                    list.Add(trimmed);
                }
            }
            if (!string.IsNullOrEmpty(friendly) && !string.Equals(friendly, "Медиаплеер", StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(friendly, "Браузер", StringComparison.OrdinalIgnoreCase) && !string.Equals(friendly, "Аудио", StringComparison.OrdinalIgnoreCase))
            {
                list.Add(friendly);
            }
            return list;
        }

        private void InvokeSessionCommandAsync(string methodName, object[] args, Type returnType, bool extraFollowUpSync)
        {
            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    object session;
                    lock (_smtcLock) { session = _boundSession; }
                    if (session == null)
                    {
                        object mgr = EnsureSmtcManager();
                        if (mgr != null) session = _mgrType.GetMethod("GetCurrentSession").Invoke(mgr, null);
                    }
                    if (session == null || _sessionType == null) return;

                    MethodInfo m = _sessionType.GetMethod(methodName);
                    if (m == null) return;

                    object op = m.Invoke(session, args);
                    if (op != null && returnType != null)
                    {
                        AwaitWinRt(op, returnType, 2000);
                    }
                    Thread.Sleep(extraFollowUpSync ? 120 : 60);
                    RequestRefreshAsync();
                    if (extraFollowUpSync)
                    {
                        Thread.Sleep(280);
                        RequestRefreshAsync();
                    }
                }
                catch { }
            });
        }

        // =====================================================================
        // WINRT SESSION & EVENT WIRING
        // =====================================================================

        private void EnsureWinRtMetadataResolved()
        {
            if (_winRtResolved) return;
            _winRtResolved = true;
            try
            {
                _mgrType = Type.GetType("Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager, Windows.Media, ContentType=WindowsRuntime");
                _sessionType = Type.GetType("Windows.Media.Control.GlobalSystemMediaTransportControlsSession, Windows.Media, ContentType=WindowsRuntime");
                _mediaPropsType = Type.GetType("Windows.Media.Control.GlobalSystemMediaTransportControlsSessionMediaProperties, Windows.Media, ContentType=WindowsRuntime");
                _playbackInfoType = Type.GetType("Windows.Media.Control.GlobalSystemMediaTransportControlsSessionPlaybackInfo, Windows.Media, ContentType=WindowsRuntime");
                _controlsType = Type.GetType("Windows.Media.Control.GlobalSystemMediaTransportControlsSessionPlaybackControls, Windows.Media, ContentType=WindowsRuntime");
                _timelinePropsType = Type.GetType("Windows.Media.Control.GlobalSystemMediaTransportControlsSessionTimelineProperties, Windows.Media, ContentType=WindowsRuntime");
                _repeatEnumType = Type.GetType("Windows.Media.MediaPlaybackAutoRepeatMode, Windows.Media, ContentType=WindowsRuntime");
                _rasType = Type.GetType("Windows.Storage.Streams.IRandomAccessStreamWithContentType, Windows.Storage, ContentType=WindowsRuntime");

                Assembly wrAsm = Assembly.Load("System.Runtime.WindowsRuntime, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b77a5c561934e089");
                if (wrAsm != null)
                {
                    Type extType = wrAsm.GetType("System.WindowsRuntimeSystemExtensions");
                    if (extType != null)
                    {
                        MethodInfo[] methods = extType.GetMethods();
                        for (int i = 0; i < methods.Length; i++)
                        {
                            MethodInfo m = methods[i];
                            if (m.Name == "AsTask" && m.IsGenericMethodDefinition)
                            {
                                ParameterInfo[] ps = m.GetParameters();
                                if (ps.Length == 1 && ps[0].ParameterType.Name == "IAsyncOperation`1")
                                {
                                    _asTaskGenericMethod = m;
                                    break;
                                }
                            }
                        }
                    }

                    Type streamExtType = wrAsm.GetType("System.IO.WindowsRuntimeStreamExtensions");
                    if (streamExtType != null)
                    {
                        MethodInfo[] sMethods = streamExtType.GetMethods();
                        for (int i = 0; i < sMethods.Length; i++)
                        {
                            MethodInfo m = sMethods[i];
                            if (m.Name == "AsStreamForRead" && m.GetParameters().Length == 1)
                            {
                                _asStreamForReadMethod = m;
                                break;
                            }
                        }
                    }
                }

                _winRtAvailable = (_mgrType != null && _sessionType != null && _mediaPropsType != null &&
                                   _playbackInfoType != null && _timelinePropsType != null && _asTaskGenericMethod != null);
            }
            catch
            {
                _winRtAvailable = false;
            }
        }

        private object EnsureSmtcManager()
        {
            lock (_smtcLock)
            {
                if (_smtcManager != null) return _smtcManager;
            }
            object op = _mgrType.GetMethod("RequestAsync").Invoke(null, null);
            object mgr = AwaitWinRt(op, _mgrType, 3000);
            if (mgr == null) return null;

            lock (_smtcLock)
            {
                if (_smtcManager == null && !_stopped)
                {
                    _smtcManager = mgr;
                    BindManagerEventsLocked();
                }
                return _smtcManager;
            }
        }

        private void BindManagerEventsLocked()
        {
            if (_smtcManager == null || _mgrType == null) return;
            MethodInfo cb = typeof(NowPlayingManager).GetMethod("OnWinRtEventCallback", BindingFlags.Instance | BindingFlags.NonPublic);
            if (cb == null) return;
            _tokCurrentSessionChanged = TryAddWinRtEvent(_mgrType, _smtcManager, "CurrentSessionChanged", cb);
            _tokSessionsChanged = TryAddWinRtEvent(_mgrType, _smtcManager, "SessionsChanged", cb);
        }

        private void UnbindManagerEventsLocked()
        {
            if (_smtcManager == null || _mgrType == null) return;
            TryRemoveWinRtEvent(_mgrType, _smtcManager, "CurrentSessionChanged", ref _tokCurrentSessionChanged);
            TryRemoveWinRtEvent(_mgrType, _smtcManager, "SessionsChanged", ref _tokSessionsChanged);
        }

        private void EnsureBoundSessionEventsLocked(object session)
        {
            if (object.ReferenceEquals(_boundSession, session)) return;
            if (_boundSession != null && session != null && object.Equals(_boundSession, session)) return;

            UnbindSessionEventsLocked();
            _boundSession = session;
            if (_boundSession == null || _sessionType == null) return;

            MethodInfo cb = typeof(NowPlayingManager).GetMethod("OnWinRtEventCallback", BindingFlags.Instance | BindingFlags.NonPublic);
            if (cb == null) return;
            _tokMediaPropsChanged = TryAddWinRtEvent(_sessionType, _boundSession, "MediaPropertiesChanged", cb);
            _tokPlaybackInfoChanged = TryAddWinRtEvent(_sessionType, _boundSession, "PlaybackInfoChanged", cb);
            _tokTimelinePropsChanged = TryAddWinRtEvent(_sessionType, _boundSession, "TimelinePropertiesChanged", cb);
        }

        private void UnbindSessionEventsLocked()
        {
            if (_boundSession != null && _sessionType != null)
            {
                TryRemoveWinRtEvent(_sessionType, _boundSession, "MediaPropertiesChanged", ref _tokMediaPropsChanged);
                TryRemoveWinRtEvent(_sessionType, _boundSession, "PlaybackInfoChanged", ref _tokPlaybackInfoChanged);
                TryRemoveWinRtEvent(_sessionType, _boundSession, "TimelinePropertiesChanged", ref _tokTimelinePropsChanged);
            }
            _boundSession = null;
        }

        private object TryAddWinRtEvent(Type targetType, object instance, string eventName, MethodInfo handlerMethod)
        {
            try
            {
                MethodInfo addM = targetType.GetMethod("add_" + eventName);
                if (addM == null) return null;
                Type delegateType = addM.GetParameters()[0].ParameterType;
                Delegate d = Delegate.CreateDelegate(delegateType, this, handlerMethod);
                return addM.Invoke(instance, new object[] { d });
            }
            catch { return null; }
        }

        private static void TryRemoveWinRtEvent(Type targetType, object instance, string eventName, ref object token)
        {
            if (token == null || instance == null || targetType == null)
            {
                token = null;
                return;
            }
            try
            {
                MethodInfo remM = targetType.GetMethod("remove_" + eventName);
                if (remM != null)
                {
                    remM.Invoke(instance, new object[] { token });
                }
            }
            catch { }
            token = null;
        }

        private void OnWinRtEventCallback(object sender, object args)
        {
            if (!_stopped) RequestRefreshAsync();
        }

        private IList ReadSessionList(object mgr)
        {
            List<object> list = new List<object>();
            try
            {
                object sessionsObj = _mgrType.GetMethod("GetSessions").Invoke(mgr, null);
                IEnumerable en = sessionsObj as IEnumerable;
                if (en != null)
                {
                    foreach (object item in en)
                    {
                        if (item != null) list.Add(item);
                    }
                }
            }
            catch { }
            return list;
        }

        private object AwaitWinRt(object winRtOp, Type resultType, int timeoutMs)
        {
            if (winRtOp == null || resultType == null || _asTaskGenericMethod == null) return null;
            Task t = (Task)_asTaskGenericMethod.MakeGenericMethod(resultType).Invoke(null, new object[] { winRtOp });
            if (!t.Wait(timeoutMs)) return null;
            return t.GetType().GetProperty("Result").GetValue(t, null);
        }

        private byte[] ReadThumbnailBytes(object thumbRef)
        {
            if (thumbRef == null || _rasType == null || _asStreamForReadMethod == null) return null;
            object ras = null;
            try
            {
                object rasOp = thumbRef.GetType().GetMethod("OpenReadAsync").Invoke(thumbRef, null);
                ras = AwaitWinRt(rasOp, _rasType, 2000);
                if (ras == null) return null;

                using (Stream st = (Stream)_asStreamForReadMethod.Invoke(null, new object[] { ras }))
                {
                    using (MemoryStream ms = new MemoryStream())
                    {
                        st.CopyTo(ms);
                        return ms.ToArray();
                    }
                }
            }
            catch { return null; }
            finally
            {
                IDisposable d = ras as IDisposable;
                if (d != null)
                {
                    try { d.Dispose(); } catch { }
                }
            }
        }

        private static int ComputeQuickHash(byte[] data)
        {
            unchecked
            {
                int h = 17;
                int step = Math.Max(1, data.Length / 64);
                for (int i = 0; i < data.Length; i += step)
                {
                    h = h * 31 + data[i];
                }
                return h;
            }
        }

        private static BitmapImage DecodeFrozenArtwork(byte[] bytes)
        {
            try
            {
                using (MemoryStream ms = new MemoryStream(bytes))
                {
                    BitmapImage bmp = new BitmapImage();
                    bmp.BeginInit();
                    bmp.DecodePixelWidth = 128;
                    bmp.CacheOption = BitmapCacheOption.OnLoad;
                    bmp.StreamSource = ms;
                    bmp.EndInit();
                    bmp.Freeze();
                    return bmp;
                }
            }
            catch { return null; }
        }

        /// <summary>
        /// Extracts a vibrant dominant accent color from album artwork for Liquid Glass ambient glow.
        /// Falls back cleanly to macOS Tahoe AccentBlue if artwork is monochrome or tiny.
        /// </summary>
        private static Color ExtractAccentColor(BitmapSource source, out bool isCustom)
        {
            isCustom = false;
            try
            {
                if (source == null || source.PixelWidth <= 0 || source.PixelHeight <= 0) return DefaultAccentColor;
                FormatConvertedBitmap fmt = new FormatConvertedBitmap(source, PixelFormats.Bgra32, null, 0);
                int w = fmt.PixelWidth;
                int h = fmt.PixelHeight;
                int stride = w * 4;
                byte[] pixels = new byte[stride * h];
                fmt.CopyPixels(pixels, stride, 0);

                const int Buckets = 24;
                double[] weights = new double[Buckets];
                double[] sumR = new double[Buckets];
                double[] sumG = new double[Buckets];
                double[] sumB = new double[Buckets];

                int stepX = Math.Max(1, w / 32);
                int stepY = Math.Max(1, h / 32);

                for (int y = 0; y < h; y += stepY)
                {
                    int rowOff = y * stride;
                    for (int x = 0; x < w; x += stepX)
                    {
                        int off = rowOff + x * 4;
                        byte b = pixels[off];
                        byte g = pixels[off + 1];
                        byte r = pixels[off + 2];
                        byte a = pixels[off + 3];
                        if (a < 180) continue;

                        double rf = r / 255.0;
                        double gf = g / 255.0;
                        double bf = b / 255.0;
                        double max = Math.Max(rf, Math.Max(gf, bf));
                        double min = Math.Min(rf, Math.Min(gf, bf));
                        double delta = max - min;
                        if (max < 0.16) continue;
                        double sat = max > 0.0001 ? (delta / max) : 0.0;
                        if (sat < 0.22 || delta < 0.08) continue;

                        double hue;
                        if (max == rf) hue = 60.0 * (((gf - bf) / delta) % 6.0);
                        else if (max == gf) hue = 60.0 * (((bf - rf) / delta) + 2.0);
                        else hue = 60.0 * (((rf - gf) / delta) + 4.0);
                        if (hue < 0.0) hue += 360.0;

                        int bucket = ((int)(hue / (360.0 / Buckets))) % Buckets;
                        double wgt = sat * sat * (0.35 + 0.65 * max);
                        weights[bucket] += wgt;
                        sumR[bucket] += r * wgt;
                        sumG[bucket] += g * wgt;
                        sumB[bucket] += b * wgt;
                    }
                }

                int bestBucket = -1;
                double bestW = 0.0;
                for (int i = 0; i < Buckets; i++)
                {
                    if (weights[i] > bestW)
                    {
                        bestW = weights[i];
                        bestBucket = i;
                    }
                }

                if (bestBucket < 0 || bestW <= 0.2) return DefaultAccentColor;

                double avgR = (sumR[bestBucket] / bestW) / 255.0;
                double avgG = (sumG[bestBucket] / bestW) / 255.0;
                double avgB = (sumB[bestBucket] / bestW) / 255.0;

                // Boost readability so dark/neon extremes stay crisp on both Light and Dark glass
                double cMax = Math.Max(avgR, Math.Max(avgG, avgB));
                if (cMax > 0.001 && cMax < 0.72)
                {
                    double boost = 0.78 / cMax;
                    avgR = Math.Min(1.0, avgR * boost);
                    avgG = Math.Min(1.0, avgG * boost);
                    avgB = Math.Min(1.0, avgB * boost);
                }

                isCustom = true;
                return Color.FromRgb(
                    (byte)Math.Max(0, Math.Min(255, (int)Math.Round(avgR * 255.0))),
                    (byte)Math.Max(0, Math.Min(255, (int)Math.Round(avgG * 255.0))),
                    (byte)Math.Max(0, Math.Min(255, (int)Math.Round(avgB * 255.0))));
            }
            catch
            {
                return DefaultAccentColor;
            }
        }

        // =====================================================================
        // WINRT REFLECTION HELPERS & FALLBACK PROCESS SCAN
        // =====================================================================

        private static string FormatSourceAppName(string app)
        {
            if (string.IsNullOrEmpty(app)) return "Медиаплеер";
            string lower = app.ToLowerInvariant();
            if (lower.Contains("yandex.desktop.music") || lower.Contains("yandexmusic") || lower.Contains("музык"))
                return "Яндекс Музыка";
            if (lower.Contains("spotify"))
                return "Spotify";
            if (lower.Contains("chrome") || lower.Contains("msedge") || lower.Contains("edge") ||
                lower.Contains("firefox") || lower.Contains("browser") || lower.Contains("opera") || lower.Contains("brave"))
                return "Браузер";
            if (lower.Contains("telegram") || lower.Contains("ime"))
                return "Telegram";
            if (lower.Contains("vlc"))
                return "VLC";
            if (lower.Contains("zune") || lower.Contains("mediaplayer"))
                return "Медиаплеер";

            string cleaned = app.Trim();
            int bang = cleaned.IndexOf('!');
            if (bang > 0) cleaned = cleaned.Substring(0, bang);
            if (cleaned.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            {
                cleaned = cleaned.Substring(0, cleaned.Length - 4);
            }
            int lastDot = cleaned.LastIndexOf('.');
            if (lastDot > 0 && lastDot < cleaned.Length - 1)
            {
                cleaned = cleaned.Substring(lastDot + 1);
            }
            return string.IsNullOrEmpty(cleaned) ? "Медиаплеер" : cleaned;
        }

        private static string CleanField(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return s.Replace("\r", " ").Replace("\n", " ").Trim();
        }

        private static object SafeInvokeMethod(object obj, Type t, string methodName)
        {
            try { return obj != null && t != null ? t.GetMethod(methodName).Invoke(obj, null) : null; }
            catch { return null; }
        }

        private static string SafeGetStringProperty(object obj, Type t, string propName)
        {
            try
            {
                if (obj == null || t == null) return "";
                object v = t.GetProperty(propName).GetValue(obj, null);
                return v != null ? v.ToString() : "";
            }
            catch { return ""; }
        }

        private static string SafeGetEnumString(object obj, Type t, string propName)
        {
            try
            {
                if (obj == null || t == null) return "";
                object v = t.GetProperty(propName).GetValue(obj, null);
                return v != null ? v.ToString() : "";
            }
            catch { return ""; }
        }

        private static string SafeGetNullableEnumString(object obj, Type t, string propName)
        {
            try
            {
                if (obj == null || t == null) return "";
                object v = t.GetProperty(propName).GetValue(obj, null);
                return v != null ? v.ToString() : "";
            }
            catch { return ""; }
        }

        private static bool SafeGetBoolProperty(object obj, Type t, string propName, bool defVal)
        {
            try
            {
                if (obj == null || t == null) return defVal;
                object v = t.GetProperty(propName).GetValue(obj, null);
                return (v is bool) ? (bool)v : defVal;
            }
            catch { return defVal; }
        }

        private static bool SafeGetNullableBool(object obj, Type t, string propName, bool defVal)
        {
            try
            {
                if (obj == null || t == null) return defVal;
                object v = t.GetProperty(propName).GetValue(obj, null);
                return (v is bool) ? (bool)v : defVal;
            }
            catch { return defVal; }
        }

        private static double SafeGetNullableDouble(object obj, Type t, string propName, double defVal)
        {
            try
            {
                if (obj == null || t == null) return defVal;
                object v = t.GetProperty(propName).GetValue(obj, null);
                if (v == null) return defVal;
                return Convert.ToDouble(v);
            }
            catch { return defVal; }
        }

        private static long SafeGetTimeSpanTicks(object obj, Type t, string propName)
        {
            try
            {
                if (obj == null || t == null) return 0L;
                object v = t.GetProperty(propName).GetValue(obj, null);
                if (v is TimeSpan) return ((TimeSpan)v).Ticks;
                return 0L;
            }
            catch { return 0L; }
        }

        private static DateTime SafeGetDateTimeOffsetUtc(object obj, Type t, string propName)
        {
            try
            {
                if (obj == null || t == null) return DateTime.MinValue;
                object v = t.GetProperty(propName).GetValue(obj, null);
                if (v is DateTimeOffset) return ((DateTimeOffset)v).UtcDateTime;
                return DateTime.MinValue;
            }
            catch { return DateTime.MinValue; }
        }

        private static MediaRepeatMode ParseRepeatMode(string raw)
        {
            if (string.Equals(raw, "Track", StringComparison.OrdinalIgnoreCase)) return MediaRepeatMode.Track;
            if (string.Equals(raw, "List", StringComparison.OrdinalIgnoreCase)) return MediaRepeatMode.List;
            return MediaRepeatMode.None;
        }

        private void FallbackScanProcessTitles()
        {
            bool found = false;
            Process[] yandexProcs = null;
            try
            {
                yandexProcs = Process.GetProcessesByName("Яндекс Музыка");
                if (yandexProcs.Length == 0)
                {
                    yandexProcs = Process.GetProcessesByName("YandexMusic");
                }

                for (int i = 0; i < yandexProcs.Length; i++)
                {
                    string winTitle = yandexProcs[i].MainWindowTitle;
                    if (!string.IsNullOrEmpty(winTitle) && !string.Equals(winTitle, "Яндекс Музыка", StringComparison.OrdinalIgnoreCase))
                    {
                        SetFallbackTrack(winTitle, "Яндекс Музыка", "ru.yandex.desktop.music");
                        found = true;
                        break;
                    }
                }
            }
            catch { }
            finally
            {
                if (yandexProcs != null)
                {
                    for (int i = 0; i < yandexProcs.Length; i++)
                    {
                        try { if (yandexProcs[i] != null) yandexProcs[i].Dispose(); } catch { }
                    }
                }
            }

            if (!found)
            {
                DispatchNoMedia();
            }
        }

        private void SetFallbackTrack(string raw, string source, string sourceAppId)
        {
            string title = raw.Trim();
            string artist = source;
            if (title.Contains(" — "))
            {
                string[] parts = title.Split(new string[] { " — " }, StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length >= 2)
                {
                    artist = parts[0].Trim();
                    title = parts[1].Trim();
                }
            }
            else if (title.Contains(" - "))
            {
                string[] parts = title.Split(new string[] { " - " }, StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length >= 2)
                {
                    artist = parts[0].Trim();
                    title = parts[1].Trim();
                }
            }

            Application app = Application.Current;
            Dispatcher disp = app != null ? app.Dispatcher : null;
            if (disp == null || disp.HasShutdownStarted) return;

            disp.BeginInvoke(new Action(delegate
            {
                CurrentInfo.HasActiveMedia = true;
                CurrentInfo.IsPlaying = true;
                CurrentInfo.SourceApp = source;
                CurrentInfo.SourceAppId = sourceAppId;
                CurrentInfo.Title = title;
                CurrentInfo.Artist = artist;
                CurrentInfo.Album = "";
                CurrentInfo.CoverImage = null;
                CurrentInfo.HasValidDuration = false;
                CurrentInfo.IsLiveStream = false;
                CurrentInfo.CanSeek = false;
                CurrentInfo.CanPrevious = false;
                CurrentInfo.CanNext = false;
                CurrentInfo.CanShuffle = false;
                CurrentInfo.CanRepeat = false;
                CurrentInfo.IsShuffleActive = false;
                CurrentInfo.RepeatMode = 0;
                CurrentInfo.PositionExactSeconds = 0.0;
                CurrentInfo.PositionSeconds = 0;
                CurrentInfo.DurationExactSeconds = 0.0;
                CurrentInfo.DurationSeconds = 0;
                CurrentInfo.HasCustomAccent = false;
                CurrentInfo.Sessions.Clear();
                CurrentInfo.SessionCount = 1;
                CurrentInfo.SessionIndex = 0;
                RaiseMediaUpdated();
            }));
        }
    }
}
