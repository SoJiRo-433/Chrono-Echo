using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Godot;

/// <summary>Maps the supplied level sprite set onto the matching scenery already placed by each room.</summary>
public static class RoomSpriteCatalog
{
    private const string SpriteFolder = "res://Assets/Sprites";
    private static readonly Dictionary<int, string[]> LevelPrefixes = new()
    {
        [1] = new[] { "tutorial_level_1_" }, [2] = new[] { "level_2_" }, [3] = new[] { "level_3_" },
        [4] = new[] { "level_4_" }, [5] = new[] { "level_5_" }, [6] = new[] { "level_6_" },
        [7] = new[] { "level_7_" }, [8] = new[] { "level_8_" }, [9] = new[] { "level_9_" },
        [10] = new[] { "level_10_" }
    };

    private static readonly Dictionary<int, string[]> SpritesByLevel = LoadSpriteNames();

    public static void Apply(Node node, int level)
    {
        if (node is not Node2D target || !SpritesByLevel.TryGetValue(level, out string[] names)) return;
        string text = Normalize(target.Name.ToString());
        if (target is Inspectable inspectable) text += " " + Normalize(inspectable.Caption);
        if (text.Length < 4) return;

        string best = null;
        int bestScore = 0;
        foreach (string file in names)
        {
            string stem = Path.GetFileNameWithoutExtension(file);
            string suffix = StripPrefix(stem, level);
            string key = Normalize(suffix);
            int score = Score(text, key);
            if (score > bestScore) { bestScore = score; best = file; }
        }
        if (best == null || bestScore < 100) return;

        Texture2D texture = ResourceLoader.Load<Texture2D>($"{SpriteFolder}/{best}");
        if (texture == null) return;
        var sprite = new Sprite2D
        {
            Name = "LevelSprite",
            Texture = texture,
            Centered = true,
            TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
            Scale = Vector2.One * 2f,
            ZIndex = 2
        };
        switch (target)
        {
            case Inspectable scenery:
                sprite.Position = scenery.Size * 0.5f;
                scenery.DrawBox = false;
                break;
            case Obstacle obstacle:
                sprite.Position = obstacle.Size * 0.5f;
                obstacle.DrawBox = false;
                break;
            case Switch puzzleSwitch:
                sprite.Position = Vector2.Zero;
                sprite.Scale = Vector2.One * (puzzleSwitch.IsPressurePlate ? 2f : 1.5f);
                break;
            default:
                return;
        }
        target.AddChild(sprite);
    }

    private static int Score(string text, string key)
    {
        if (key.Length < 4) return 0;
        if (text == key || text.Contains(key, StringComparison.Ordinal)) return 1000 + key.Length;
        if (key.Contains(text, StringComparison.Ordinal) && text.Length >= 5) return 800 + text.Length;
        string[] words = key.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        int hits = words.Count(word => word.Length > 2 && text.Contains(word, StringComparison.Ordinal));
        if (hits < 2) return 0;
        return 100 + hits * 10 + words.Where(word => word.Length > 2 && text.Contains(word, StringComparison.Ordinal)).Sum(word => word.Length);
    }

    private static string StripPrefix(string stem, int level)
    {
        string[] prefixes = LevelPrefixes[level];
        foreach (string prefix in prefixes)
            if (stem.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return stem[prefix.Length..].Replace('_', ' ');
        return stem.Replace('_', ' ');
    }

    private static string Normalize(string value)
    {
        string spaced = Regex.Replace(value ?? "", "(?<=[a-z0-9])(?=[A-Z])", " ");
        return string.Join(" ", Regex.Split(spaced.ToLowerInvariant(), "[^a-z0-9]+").Where(part => part.Length > 0));
    }

    private static Dictionary<int, string[]> LoadSpriteNames()
    {
        var result = new Dictionary<int, string[]>();
        foreach ((int level, string[] prefixes) in LevelPrefixes)
        {
            result[level] = prefixes.SelectMany(prefix => DirAccess.GetFilesAt(SpriteFolder)
                .Where(file => file.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))).ToArray();
        }
        return result;
    }
}
