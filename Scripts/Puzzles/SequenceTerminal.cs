using Godot;
using System.Collections.Generic;

/// <summary>Randomized five-round Simon Says diagnostic terminal with a medical-console UI.</summary>
public partial class SequenceTerminal : Node2D, IInteractable
{
    private const string CreditsScene = "res://Scenes/CreditsScreen.tscn";
    private const int TotalRounds = 5;
    private const float FlashDuration = 0.42f;
    private const float GapDuration = 0.18f;

    [Export] public string FlagToSet { get; set; } = "F4_scan";
    [Export] public string ContinueDialogueId { get; set; } = "level4_diagnostic_terminal";
    [Export] public Vector2 Size { get; set; } = new Vector2(44f, 30f);
    [Export] public string Caption { get; set; } = "DIAGNOSTIC TERMINAL (E)";

    private static readonly Color[] PadPalette =
    {
        new(0.14f, 0.72f, 0.92f), // Cyan
        new(0.18f, 0.80f, 0.52f), // Emerald
        new(0.95f, 0.70f, 0.20f), // Amber
        new(0.68f, 0.45f, 0.96f), // Violet
        new(0.95f, 0.36f, 0.44f), // Coral
    };

    private CanvasLayer _layer;
    private Control _uiRoot;
    private Label _roundLabel;
    private Label _statusLabel;
    private Label _inputLabel;
    private readonly Panel[] _roundDots = new Panel[TotalRounds];
    private readonly Button[] _pads = new Button[TotalRounds];
    private readonly Color[] _padColors = new Color[TotalRounds];

    private readonly List<int> _input = new();
    private readonly List<int> _sequence = new();
    private int _round = 1;

    private bool _isPlayingBack;
    private int _playbackIndex;
    private float _playbackTimer;
    private bool _playbackLit;
    private int _flashPadIndex = -1;
    private float _flashTimer;
    private bool _awaitingErrorPause;
    private float _errorTimer;

    public Rect2 InteractionBounds => new Rect2(Position - Size * 0.5f, Size);

    public float DistanceTo(Vector2 from) => InteractionBounds.DistanceToPoint(from);

    public void Interact(Entity interactor)
    {
        if (_layer == null) BuildUi();
        RandomizeTerminal();
        GameStateManager.Instance?.SetPaused(true);
        _layer.Visible = true;
        _round = 1;
        _input.Clear();
        StartRoundPlayback();
    }

    private void RandomizeTerminal()
    {
        _sequence.Clear();
        for (int i = 0; i < TotalRounds; i++)
            _sequence.Add(GD.RandRange(1, TotalRounds));

        // Shuffle pad colors each time the terminal is opened
        var colors = new List<Color>(PadPalette);
        for (int i = colors.Count - 1; i > 0; i--)
        {
            int j = (int)GD.RandRange(0, i);
            (colors[i], colors[j]) = (colors[j], colors[i]);
        }
        for (int i = 0; i < TotalRounds; i++)
            _padColors[i] = colors[i];

        RefreshPadStyles();
    }

    public override void _Ready()
    {
        Label label = new Label
        {
            Text = Caption,
            Position = new Vector2(-Size.X * 0.5f, -Size.Y * 0.5f - 16f),
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        label.AddThemeFontSizeOverride("font_size", 12);
        label.AddThemeColorOverride("font_color", new Color(0.65f, 0.9f, 1f));
        AddChild(label);
        QueueRedraw();
    }

    public override void _Draw()
    {
        Rect2 box = new Rect2(-Size * 0.5f, Size);
        DrawRect(box, new Color(0.1f, 0.14f, 0.18f, 0.95f));
        DrawRect(box, new Color(0.55f, 0.9f, 1f, 0.9f), false, 2f);
        DrawRect(new Rect2(box.Position + new Vector2(4f, 4f), new Vector2(box.Size.X - 8f, 10f)), new Color(0.22f, 0.6f, 0.75f, 0.95f));
        DrawRect(new Rect2(box.Position + new Vector2(4f, 18f), new Vector2(box.Size.X - 8f, 4f)), new Color(0.4f, 0.85f, 1f, 0.6f));
    }

    private void BuildUi()
    {
        _layer = new CanvasLayer { Layer = 20, Visible = false, ProcessMode = ProcessModeEnum.Always };

        var host = new TerminalUiHost(this)
        {
            Theme = UiHelper.GetTheme(),
            ProcessMode = ProcessModeEnum.Always
        };
        host.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        _uiRoot = host;
        _layer.AddChild(host);

        var dim = new ColorRect
        {
            Color = new Color(0.02f, 0.04f, 0.08f, 0.78f),
            MouseFilter = Control.MouseFilterEnum.Stop
        };
        host.AddChild(dim);
        dim.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);

        var center = new CenterContainer();
        host.AddChild(center);
        center.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);

        var panel = new PanelContainer { CustomMinimumSize = new Vector2(640f, 380f) };
        var panelStyle = new StyleBoxFlat
        {
            BgColor = new Color(0.05f, 0.08f, 0.13f, 0.97f),
            BorderColor = new Color(0.22f, 0.75f, 0.96f, 0.9f),
            CornerRadiusTopLeft = 14,
            CornerRadiusTopRight = 14,
            CornerRadiusBottomLeft = 14,
            CornerRadiusBottomRight = 14,
            BorderWidthLeft = 2,
            BorderWidthRight = 2,
            BorderWidthTop = 2,
            BorderWidthBottom = 2,
            ContentMarginLeft = 28,
            ContentMarginRight = 28,
            ContentMarginTop = 24,
            ContentMarginBottom = 24
        };
        panel.AddThemeStyleboxOverride("panel", panelStyle);
        center.AddChild(panel);

        var stack = new VBoxContainer();
        stack.AddThemeConstantOverride("separation", 16);
        panel.AddChild(stack);

        var title = new Label
        {
            Text = "MEDICAL DIAGNOSTIC TERMINAL",
            HorizontalAlignment = HorizontalAlignment.Center
        };
        title.AddThemeFontSizeOverride("font_size", 24);
        title.AddThemeColorOverride("font_color", new Color(0.45f, 0.88f, 1f));
        stack.AddChild(title);

        var roundRow = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        roundRow.AddThemeConstantOverride("separation", 12);
        stack.AddChild(roundRow);

        _roundLabel = new Label { Text = "ROUND 1 / 5" };
        _roundLabel.AddThemeFontSizeOverride("font_size", 16);
        _roundLabel.AddThemeColorOverride("font_color", new Color(0.82f, 0.90f, 0.98f));
        roundRow.AddChild(_roundLabel);

        for (int i = 0; i < TotalRounds; i++)
        {
            var dot = new Panel { CustomMinimumSize = new Vector2(18f, 10f) };
            _roundDots[i] = dot;
            roundRow.AddChild(dot);
        }

        _statusLabel = new Label
        {
            Text = "OBSERVE SEQUENCE...",
            HorizontalAlignment = HorizontalAlignment.Center
        };
        _statusLabel.AddThemeFontSizeOverride("font_size", 18);
        _statusLabel.AddThemeColorOverride("font_color", new Color(1f, 0.85f, 0.40f));
        stack.AddChild(_statusLabel);

        var padRow = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        padRow.AddThemeConstantOverride("separation", 14);
        stack.AddChild(padRow);

        for (int i = 0; i < TotalRounds; i++)
        {
            int value = i + 1;
            var pad = new Button
            {
                Text = value.ToString(),
                CustomMinimumSize = new Vector2(96f, 96f)
            };
            pad.AddThemeFontSizeOverride("font_size", 28);
            pad.Pressed += () => Press(value);
            _pads[i] = pad;
            padRow.AddChild(pad);
        }

        _inputLabel = new Label
        {
            Text = "INPUT: —",
            HorizontalAlignment = HorizontalAlignment.Center
        };
        _inputLabel.AddThemeFontSizeOverride("font_size", 16);
        _inputLabel.AddThemeColorOverride("font_color", new Color(0.68f, 0.78f, 0.88f));
        stack.AddChild(_inputLabel);

        var footer = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        footer.AddThemeConstantOverride("separation", 16);
        stack.AddChild(footer);

        var replayBtn = new Button { Text = "Replay Sequence", CustomMinimumSize = new Vector2(200f, 44f) };
        replayBtn.Pressed += StartRoundPlayback;
        footer.AddChild(replayBtn);

        var closeBtn = new Button { Text = "Close [Esc]", CustomMinimumSize = new Vector2(160f, 44f) };
        closeBtn.Pressed += CloseTerminal;
        footer.AddChild(closeBtn);

        AddChild(_layer);
    }

    internal void TickUi(float dt)
    {
        if (_layer == null || !_layer.Visible) return;

        if (_awaitingErrorPause)
        {
            _errorTimer -= dt;
            if (_errorTimer <= 0f)
            {
                _awaitingErrorPause = false;
                StartRoundPlayback();
            }
            return;
        }

        if (_flashPadIndex >= 0)
        {
            _flashTimer -= dt;
            if (_flashTimer <= 0f)
            {
                _flashPadIndex = -1;
                RefreshPadStyles();
            }
        }

        if (!_isPlayingBack) return;

        _playbackTimer -= dt;
        if (_playbackTimer > 0f) return;

        if (_playbackLit)
        {
            _playbackLit = false;
            _playbackIndex++;
            _playbackTimer = GapDuration;
            RefreshPadStyles();
            return;
        }

        if (_playbackIndex >= _round)
        {
            _isPlayingBack = false;
            RefreshUiState("YOUR TURN — REPEAT SEQUENCE", new Color(0.45f, 0.95f, 0.65f));
            return;
        }

        _playbackLit = true;
        _playbackTimer = FlashDuration;
        RefreshPadStyles();
    }

    internal void HandleKey(InputEvent @event)
    {
        if (_layer == null || !_layer.Visible) return;
        if (@event is not InputEventKey key || !key.Pressed || key.Echo) return;

        if (key.Keycode == Key.Escape)
        {
            GetViewport().SetInputAsHandled();
            CloseTerminal();
            return;
        }

        int num = key.Keycode switch
        {
            Key.Key1 or Key.Kp1 => 1,
            Key.Key2 or Key.Kp2 => 2,
            Key.Key3 or Key.Kp3 => 3,
            Key.Key4 or Key.Kp4 => 4,
            Key.Key5 or Key.Kp5 => 5,
            _ => 0
        };
        if (num > 0)
        {
            GetViewport().SetInputAsHandled();
            Press(num);
        }
    }

    private void StartRoundPlayback()
    {
        _input.Clear();
        _isPlayingBack = true;
        _playbackIndex = 0;
        _playbackLit = false;
        _playbackTimer = 0.25f;
        _flashPadIndex = -1;
        RefreshUiState("OBSERVE SEQUENCE...", new Color(1f, 0.85f, 0.40f));
    }

    private void RefreshUiState(string status, Color statusColor)
    {
        if (_roundLabel != null) _roundLabel.Text = $"ROUND {_round} / {TotalRounds}";
        if (_statusLabel != null)
        {
            _statusLabel.Text = status;
            _statusLabel.AddThemeColorOverride("font_color", statusColor);
        }
        if (_inputLabel != null)
            _inputLabel.Text = _input.Count == 0
                ? $"PROGRESS: 0 / {_round}"
                : $"PROGRESS: {_input.Count} / {_round}   ({string.Join(" · ", _input)})";

        for (int i = 0; i < TotalRounds; i++)
        {
            if (_roundDots[i] == null) continue;
            Color dotColor = (i + 1) < _round
                ? new Color(0.25f, 0.90f, 0.55f)
                : (i + 1) == _round
                    ? new Color(0.35f, 0.85f, 1.0f)
                    : new Color(0.20f, 0.25f, 0.34f);

            _roundDots[i].AddThemeStyleboxOverride("panel", new StyleBoxFlat
            {
                BgColor = dotColor,
                CornerRadiusTopLeft = 4,
                CornerRadiusTopRight = 4,
                CornerRadiusBottomLeft = 4,
                CornerRadiusBottomRight = 4
            });
        }

        RefreshPadStyles();
    }

    private void RefreshPadStyles()
    {
        int activePad = -1;
        if (_isPlayingBack && _playbackLit && _playbackIndex < _round)
            activePad = _sequence[_playbackIndex] - 1;
        else if (_flashPadIndex >= 0)
            activePad = _flashPadIndex;

        for (int i = 0; i < TotalRounds; i++)
        {
            if (_pads[i] == null) continue;
            bool lit = i == activePad;
            Color baseCol = _padColors[i];
            Color bg = lit ? baseCol.Lightened(0.35f) : baseCol.Darkened(0.62f);
            Color border = lit ? Colors.White : baseCol;

            var style = new StyleBoxFlat
            {
                BgColor = bg,
                BorderColor = border,
                CornerRadiusTopLeft = 10,
                CornerRadiusTopRight = 10,
                CornerRadiusBottomLeft = 10,
                CornerRadiusBottomRight = 10,
                BorderWidthLeft = lit ? 3 : 2,
                BorderWidthRight = lit ? 3 : 2,
                BorderWidthTop = lit ? 3 : 2,
                BorderWidthBottom = lit ? 3 : 2
            };
            _pads[i].AddThemeStyleboxOverride("normal", style);
            _pads[i].AddThemeStyleboxOverride("hover", style);
            _pads[i].AddThemeStyleboxOverride("pressed", style);
            _pads[i].AddThemeStyleboxOverride("focus", style);
            _pads[i].AddThemeColorOverride("font_color", lit ? Colors.Black : Colors.White);
        }
    }

    private void Press(int value)
    {
        if (_isPlayingBack || _awaitingErrorPause) return;

        _flashPadIndex = value - 1;
        _flashTimer = 0.22f;

        int expected = _sequence[_input.Count];
        if (value != expected)
        {
            _input.Clear();
            _awaitingErrorPause = true;
            _errorTimer = 0.75f;
            RefreshUiState("MISMATCH — REPLAYING ROUND...", new Color(1f, 0.38f, 0.38f));
            return;
        }

        _input.Add(value);
        if (_input.Count < _round)
        {
            RefreshUiState("YOUR TURN — REPEAT SEQUENCE", new Color(0.45f, 0.95f, 0.65f));
            return;
        }

        if (_round == TotalRounds)
        {
            GameStateManager.Instance?.SetFlag(FlagToSet, true);
            _layer.Visible = false;
            GameStateManager.Instance?.SetPaused(false);
            (GetParent() as Room)?.Dialogue?.StartDialogue(ContinueDialogueId);
            return;
        }

        _round++;
        _input.Clear();
        StartRoundPlayback();
    }

    private void CloseTerminal()
    {
        if (_layer == null) return;
        _isPlayingBack = false;
        _awaitingErrorPause = false;
        _layer.Visible = false;
        GameStateManager.Instance?.SetPaused(false);
    }

    private sealed partial class TerminalUiHost : Control
    {
        private readonly SequenceTerminal _owner;
        public TerminalUiHost(SequenceTerminal owner) => _owner = owner;
        public override void _Process(double delta) => _owner.TickUi((float)delta);
        public override void _UnhandledInput(InputEvent @event) => _owner.HandleKey(@event);
    }
}
