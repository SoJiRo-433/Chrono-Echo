using System.Collections.Generic;
using Godot;

/// <summary>Displays the 13 credit slides with 5-second duration, fade transitions,
/// Skip button / long-press F, and a center-bottom Back to Main Menu button on the last slide.</summary>
public partial class CreditsScreen : Control
{
	private const string MainMenuScene = "res://main_menu.tscn";
	private const int SlideCount = 13;
	private const float HoldDuration = 4.0f;
	private const float FadeDuration = 1.0f; // 4s hold + 1s fade = 5s per slide
	private const float SkipHoldSeconds = 1.2f;

	private readonly List<Texture2D> _slides = new();
	private TextureRect _currentImage;
	private TextureRect _nextImage;
	private Button _skipButton;
	private Control _holdHintBox;
	private ProgressBar _holdProgress;
	private Button _backButton;

	private int _slideIndex;
	private float _phaseElapsed;
	private bool _isFading;
	private bool _onLastSlide;
	private float _fHoldElapsed;
	private bool _exiting;

	public override void _Ready()
	{
		Theme = UiHelper.GetTheme();
		ProcessMode = ProcessModeEnum.Always;
		SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
		GetTree().Paused = false;

		AudioManager.Instance?.StopLoopingSfx();
		AudioManager.Instance?.PlayMusic(BgmTrack.Credits);

		for (int i = 1; i <= SlideCount; i++)
		{
			Texture2D tex = ResourceLoader.Load<Texture2D>($"res://Assets/Credits/{i}.png");
			if (tex != null) _slides.Add(tex);
		}

		BuildUi();

		if (_slides.Count == 0)
		{
			ShowLastSlideState();
			return;
		}

		_currentImage.Texture = _slides[0];
		_currentImage.Modulate = new Color(1f, 1f, 1f, 1f);
		_nextImage.Modulate = new Color(1f, 1f, 1f, 0f);

		if (_slides.Count == 1)
			ShowLastSlideState();
	}

	private void BuildUi()
	{
		var bg = new ColorRect
		{
			Color = Colors.Black,
			MouseFilter = MouseFilterEnum.Stop
		};
		AddChild(bg);
		bg.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);

		_currentImage = CreateSlideRect("CurrentSlide");
		AddChild(_currentImage);

		_nextImage = CreateSlideRect("NextSlide");
		_nextImage.Modulate = new Color(1f, 1f, 1f, 0f);
		AddChild(_nextImage);

		// Top-right Skip button + long-press F indicator
		var topRight = new VBoxContainer
		{
			AnchorLeft = 1f,
			AnchorTop = 0f,
			AnchorRight = 1f,
			AnchorBottom = 0f,
			OffsetLeft = -240f,
			OffsetTop = 24f,
			OffsetRight = -24f,
			OffsetBottom = 110f,
			Alignment = BoxContainer.AlignmentMode.Begin
		};
		topRight.AddThemeConstantOverride("separation", 6);
		AddChild(topRight);

		_skipButton = new Button
		{
			Text = "Skip",
			CustomMinimumSize = new Vector2(180f, 44f),
			SizeFlagsHorizontal = SizeFlags.ShrinkEnd
		};
		_skipButton.Pressed += ReturnToMainMenu;
		topRight.AddChild(_skipButton);

		_holdHintBox = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ShrinkEnd };
		_holdHintBox.AddThemeConstantOverride("separation", 4);
		var holdLabel = new Label
		{
			Text = "Hold [F] to Skip",
			HorizontalAlignment = HorizontalAlignment.Right
		};
		holdLabel.AddThemeFontSizeOverride("font_size", 14);
		holdLabel.AddThemeColorOverride("font_color", new Color(0.85f, 0.88f, 0.94f, 0.9f));
		_holdHintBox.AddChild(holdLabel);

		_holdProgress = new ProgressBar
		{
			MinValue = 0f,
			MaxValue = 1f,
			Value = 0f,
			ShowPercentage = false,
			CustomMinimumSize = new Vector2(180f, 8f)
		};
		_holdHintBox.AddChild(_holdProgress);
		topRight.AddChild(_holdHintBox);

		// Center-bottom "Back to Main Menu" button (shown on the last picture)
		_backButton = new Button
		{
			Text = "Back to Main Menu",
			CustomMinimumSize = new Vector2(300f, 54f),
			Visible = false,
			AnchorLeft = 0.5f,
			AnchorTop = 1f,
			AnchorRight = 0.5f,
			AnchorBottom = 1f,
			OffsetLeft = -150f,
			OffsetTop = -84f,
			OffsetRight = 150f,
			OffsetBottom = -30f
		};
		_backButton.Pressed += ReturnToMainMenu;
		AddChild(_backButton);
	}

	private static TextureRect CreateSlideRect(string name)
	{
		var rect = new TextureRect
		{
			Name = name,
			ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
			StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
			MouseFilter = MouseFilterEnum.Ignore
		};
		rect.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
		return rect;
	}

	public override void _Process(double delta)
	{
		if (_exiting) return;
		float dt = (float)delta;

		HandleSkipKey(dt);
		if (_onLastSlide || _slides.Count <= 1) return;

		_phaseElapsed += dt;
		if (!_isFading)
		{
			if (_phaseElapsed >= HoldDuration)
			{
				_isFading = true;
				_phaseElapsed = 0f;
				_nextImage.Texture = _slides[_slideIndex + 1];
				_nextImage.Modulate = new Color(1f, 1f, 1f, 0f);
			}
			return;
		}

		float t = Mathf.Clamp(_phaseElapsed / FadeDuration, 0f, 1f);
		_currentImage.Modulate = new Color(1f, 1f, 1f, 1f - t);
		_nextImage.Modulate = new Color(1f, 1f, 1f, t);

		if (t >= 1f)
		{
			_slideIndex++;
			_isFading = false;
			_phaseElapsed = 0f;

			_currentImage.Texture = _slides[_slideIndex];
			_currentImage.Modulate = new Color(1f, 1f, 1f, 1f);
			_nextImage.Modulate = new Color(1f, 1f, 1f, 0f);

			if (_slideIndex >= _slides.Count - 1)
				ShowLastSlideState();
		}
	}

	private void HandleSkipKey(float dt)
	{
		if (Input.IsKeyPressed(Key.F))
		{
			_fHoldElapsed += dt;
			if (_holdProgress != null)
				_holdProgress.Value = Mathf.Clamp(_fHoldElapsed / SkipHoldSeconds, 0f, 1f);

			if (_fHoldElapsed >= SkipHoldSeconds)
				ReturnToMainMenu();
		}
		else if (_fHoldElapsed > 0f)
		{
			_fHoldElapsed = 0f;
			if (_holdProgress != null) _holdProgress.Value = 0f;
		}
	}

	private void ShowLastSlideState()
	{
		_onLastSlide = true;
		if (_skipButton != null) _skipButton.Visible = false;
		if (_holdHintBox != null) _holdHintBox.Visible = false;
		if (_backButton != null)
		{
			_backButton.Visible = true;
			_backButton.GrabFocus();
		}
	}

	private void ReturnToMainMenu()
	{
		if (_exiting) return;
		_exiting = true;
		GetTree()?.ChangeSceneToFile(MainMenuScene);
	}
}
