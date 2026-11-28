using System.Collections.Generic;
using Godot;

public enum BgmTrack
{
    None,
    MainMenu1,
    MainMenu2,
    ClassroomAmbiance,
    AreaAmbiance,
    AiryAmbiance,
    HumAmbiance,
    FinalRoomBg,
    WindAmbiance,
    FinalDecisionBg,
    Credits
}

public enum SfxTrack
{
    UiClick,
    EchoPressR,
    EchoTimer,
    LivesDeduct,
    DeathAudio,
    WalkTile,
    WalkWood,
    GlassStep
}

/// <summary>Centralized audio manager handling BGM, ambiance, and SFX with per-track volume calibration.</summary>
public partial class AudioManager : Node
{
    public static AudioManager Instance { get; private set; }

    private readonly record struct TrackConfig(string Path, float VolumeDb, bool Loop);

    // Per-audio volume offsets calibrated from measured RMS/peak dB so quiet tracks are audible
    // and loud tracks do not overpower dialogue or clip.
    private static readonly Dictionary<BgmTrack, TrackConfig> BgmConfigs = new()
    {
        [BgmTrack.MainMenu1]         = new("res://Assets/Audio/Background/mainMenuBG.wav",       0.0f,  false),
        [BgmTrack.MainMenu2]         = new("res://Assets/Audio/Background/mainMenuBG2.wav",     -3.0f,  false),
        [BgmTrack.ClassroomAmbiance] = new("res://Assets/Audio/Background/classroomAmbiance.wav", 14.0f, true),
        [BgmTrack.AreaAmbiance]      = new("res://Assets/Audio/Background/areaAmbiance.wav",    -16.0f, true),
        [BgmTrack.AiryAmbiance]      = new("res://Assets/Audio/Background/airyAmbiance.ogg",     -4.0f, true),
        [BgmTrack.HumAmbiance]       = new("res://Assets/Audio/Background/humAmbiance.wav",      -6.0f, true),
        [BgmTrack.FinalRoomBg]       = new("res://Assets/Audio/Background/finalRoomBG.wav",      -5.0f, true),
        [BgmTrack.WindAmbiance]      = new("res://Assets/Audio/Background/windAmbiance.wav",     12.0f, true),
        [BgmTrack.FinalDecisionBg]   = new("res://Assets/Audio/Background/finalDecisionBG.wav",   3.5f, true),
        [BgmTrack.Credits]           = new("res://Assets/Audio/Background/credits.wav",         -11.0f, true),
    };

    private static readonly Dictionary<SfxTrack, TrackConfig> SfxConfigs = new()
    {
        [SfxTrack.UiClick]     = new("res://Assets/Audio/SFX/sfxClick.ogg",    -4.0f, false),
        [SfxTrack.EchoPressR]  = new("res://Assets/Audio/SFX/echoPressR.wav",  22.0f, false),
        [SfxTrack.EchoTimer]   = new("res://Assets/Audio/SFX/echoTimer.wav",    4.0f, true),
        [SfxTrack.LivesDeduct] = new("res://Assets/Audio/SFX/livesDeduct.mp3", -2.0f, false),
        [SfxTrack.DeathAudio]  = new("res://Assets/Audio/SFX/deathAudio.wav",   9.5f, false),
        [SfxTrack.WalkTile]    = new("res://Assets/Audio/SFX/walkTile.wav",    10.0f, true),
        [SfxTrack.WalkWood]    = new("res://Assets/Audio/SFX/walkWood.wav",     6.0f, true),
        [SfxTrack.GlassStep]   = new("res://Assets/Audio/SFX/glassStep.wav",    8.0f, true),
    };

    private readonly Dictionary<string, AudioStream> _streamCache = new();
    private readonly List<AudioStreamPlayer> _sfxPool = new();
    private const int SfxPoolSize = 8;

    private AudioStreamPlayer _bgmPlayer;
    private AudioStreamPlayer _footstepPlayer;
    private AudioStreamPlayer _glassFootstepPlayer;
    private AudioStreamPlayer _echoTimerPlayer;

    private BgmTrack _currentBgm = BgmTrack.None;
    private bool _mainMenuCycleActive;
    private int _mainMenuIndex;
    private SfxTrack _currentFootstepTrack = SfxTrack.WalkTile;

    public override void _EnterTree()
    {
        if (Instance != null && Instance != this) { QueueFree(); return; }
        Instance = this;
        ProcessMode = ProcessModeEnum.Always;
    }

    public override void _Ready()
    {
        if (Instance != this) return;
        SettingsManager.EnsureAudioBuses();

        _bgmPlayer = new AudioStreamPlayer { Name = "BgmPlayer", Bus = SettingsManager.MusicBus };
        _bgmPlayer.Finished += OnBgmFinished;
        AddChild(_bgmPlayer);

        _footstepPlayer = new AudioStreamPlayer { Name = "FootstepPlayer", Bus = SettingsManager.SfxBus };
        _footstepPlayer.Finished += () => { if (_footstepPlayer.Stream != null) _footstepPlayer.Play(); };
        AddChild(_footstepPlayer);

        _glassFootstepPlayer = new AudioStreamPlayer { Name = "GlassFootstepPlayer", Bus = SettingsManager.SfxBus };
        _glassFootstepPlayer.Finished += () => { if (_glassFootstepPlayer.Stream != null) _glassFootstepPlayer.Play(); };
        AddChild(_glassFootstepPlayer);

        _echoTimerPlayer = new AudioStreamPlayer { Name = "EchoTimerPlayer", Bus = SettingsManager.SfxBus };
        _echoTimerPlayer.Finished += () => { if (_echoTimerPlayer.Stream != null) _echoTimerPlayer.Play(); };
        AddChild(_echoTimerPlayer);

        for (int i = 0; i < SfxPoolSize; i++)
        {
            var player = new AudioStreamPlayer { Name = $"SfxPlayer_{i}", Bus = SettingsManager.SfxBus };
            AddChild(player);
            _sfxPool.Add(player);
        }

        GetTree().NodeAdded += OnNodeAdded;
        HookButtonsRecursive(GetTree().Root);

        if (GameStateManager.Instance != null)
            GameStateManager.Instance.PauseChanged += OnPauseChanged;
    }

    public override void _ExitTree()
    {
        if (GameStateManager.Instance != null)
            GameStateManager.Instance.PauseChanged -= OnPauseChanged;
        if (GetTree() != null) GetTree().NodeAdded -= OnNodeAdded;
        if (Instance == this) Instance = null;
    }

    private void OnPauseChanged(bool isPaused)
    {
        if (isPaused) StopLoopingSfx();
    }

    public void PlayMainMenuMusic()
    {
        StopLoopingSfx();
        if (_mainMenuCycleActive && _bgmPlayer.Playing) return;
        _mainMenuCycleActive = true;
        _mainMenuIndex = 0;
        PlayBgmInternal(BgmTrack.MainMenu1);
    }

    public void PlayRoomMusic(int levelNumber, string scenePath = "")
    {
        _mainMenuCycleActive = false;
        BgmTrack track = levelNumber switch
        {
            1 => BgmTrack.HumAmbiance,
            2 or 6 => BgmTrack.AreaAmbiance,
            3 or 7 => BgmTrack.AiryAmbiance,
            4 or 5 or 8 => BgmTrack.HumAmbiance,
            9 => BgmTrack.FinalRoomBg,
            10 => BgmTrack.WindAmbiance,
            _ => BgmTrack.AreaAmbiance
        };
        PlayMusic(track);
    }

    public void PlayMusic(BgmTrack track)
    {
        _mainMenuCycleActive = false;
        if (track == BgmTrack.None)
        {
            StopMusic();
            return;
        }
        if (_currentBgm == track && _bgmPlayer.Playing) return;
        PlayBgmInternal(track);
    }

    public void StopMusic()
    {
        _mainMenuCycleActive = false;
        _currentBgm = BgmTrack.None;
        _bgmPlayer.Stop();
    }

    public void PlaySfx(SfxTrack track)
    {
        if (!SfxConfigs.TryGetValue(track, out TrackConfig cfg)) return;
        AudioStream stream = LoadStream(cfg.Path);
        if (stream == null) return;

        AudioStreamPlayer player = GetAvailableSfxPlayer();
        player.Stream = stream;
        player.VolumeDb = cfg.VolumeDb;
        player.Play();
    }

    public void SetFootstepMoving(bool moving, bool woodFloor, bool onGlass = false)
    {
        if (!moving)
        {
            if (_footstepPlayer.Playing) _footstepPlayer.Stop();
            if (_glassFootstepPlayer.Playing) _glassFootstepPlayer.Stop();
            return;
        }

        SfxTrack desired = woodFloor ? SfxTrack.WalkWood : SfxTrack.WalkTile;
        if (!SfxConfigs.TryGetValue(desired, out TrackConfig cfg)) return;

        if (_currentFootstepTrack != desired || _footstepPlayer.Stream == null)
        {
            _currentFootstepTrack = desired;
            _footstepPlayer.Stream = LoadStream(cfg.Path);
        }

        _footstepPlayer.VolumeDb = cfg.VolumeDb;
        if (_footstepPlayer.Stream != null && !_footstepPlayer.Playing)
            _footstepPlayer.Play();

        if (!onGlass)
        {
            if (_glassFootstepPlayer.Playing) _glassFootstepPlayer.Stop();
            return;
        }

        if (SfxConfigs.TryGetValue(SfxTrack.GlassStep, out TrackConfig glassCfg))
        {
            if (_glassFootstepPlayer.Stream == null)
                _glassFootstepPlayer.Stream = LoadStream(glassCfg.Path);
            _glassFootstepPlayer.VolumeDb = glassCfg.VolumeDb;
            if (_glassFootstepPlayer.Stream != null && !_glassFootstepPlayer.Playing)
                _glassFootstepPlayer.Play();
        }
    }

    public void SetEchoTimerActive(bool active)
    {
        if (!active)
        {
            if (_echoTimerPlayer.Playing) _echoTimerPlayer.Stop();
            return;
        }

        if (!SfxConfigs.TryGetValue(SfxTrack.EchoTimer, out TrackConfig cfg)) return;
        if (_echoTimerPlayer.Stream == null)
            _echoTimerPlayer.Stream = LoadStream(cfg.Path);

        _echoTimerPlayer.VolumeDb = cfg.VolumeDb;
        if (_echoTimerPlayer.Stream != null && !_echoTimerPlayer.Playing)
            _echoTimerPlayer.Play();
    }

    public void StopLoopingSfx()
    {
        _footstepPlayer?.Stop();
        _glassFootstepPlayer?.Stop();
        _echoTimerPlayer?.Stop();
    }

    private void PlayBgmInternal(BgmTrack track)
    {
        if (!BgmConfigs.TryGetValue(track, out TrackConfig cfg)) return;
        AudioStream stream = LoadStream(cfg.Path);
        if (stream == null) return;

        _currentBgm = track;
        _bgmPlayer.Stream = stream;
        _bgmPlayer.VolumeDb = cfg.VolumeDb;
        _bgmPlayer.Play();
    }

    private void OnBgmFinished()
    {
        if (_mainMenuCycleActive)
        {
            _mainMenuIndex = (_mainMenuIndex + 1) % 2;
            PlayBgmInternal(_mainMenuIndex == 0 ? BgmTrack.MainMenu1 : BgmTrack.MainMenu2);
            return;
        }

        if (_currentBgm != BgmTrack.None && BgmConfigs.TryGetValue(_currentBgm, out TrackConfig cfg) && cfg.Loop)
            _bgmPlayer.Play();
    }

    private AudioStream LoadStream(string path)
    {
        if (_streamCache.TryGetValue(path, out AudioStream cached)) return cached;
        var loaded = ResourceLoader.Load<AudioStream>(path);
        if (loaded == null) GD.PushWarning($"AudioManager: failed to load '{path}'.");
        else _streamCache[path] = loaded;
        return loaded;
    }

    private AudioStreamPlayer GetAvailableSfxPlayer()
    {
        foreach (AudioStreamPlayer player in _sfxPool)
            if (!player.Playing) return player;
        return _sfxPool[0];
    }

    private void OnNodeAdded(Node node)
    {
        if (node is BaseButton button) HookButton(button);
    }

    private void HookButtonsRecursive(Node node)
    {
        if (node is BaseButton button) HookButton(button);
        foreach (Node child in node.GetChildren()) HookButtonsRecursive(child);
    }

    private void HookButton(BaseButton button)
    {
        if (button.HasMeta("_audio_click_hooked")) return;
        button.SetMeta("_audio_click_hooked", true);
        button.Pressed += OnAnyButtonPressed;
    }

    private void OnAnyButtonPressed() => PlaySfx(SfxTrack.UiClick);
}
