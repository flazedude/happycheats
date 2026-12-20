using System.Globalization;

namespace HappyCheats.Core.EldenRing;

public sealed partial class EldenRingMemory
{
    // PlayerGameData base attributes. Never adjust another field (including level) implicitly.
    private static readonly (FeatureDefinition Definition, int Offset)[] CharacterFields =
    [
        (AttributeEditor("er_vigor", "Vigor", "生命力"), 0x3C),
        (AttributeEditor("er_mind", "Mind", "集中力"), 0x40),
        (AttributeEditor("er_endurance", "Endurance", "耐力"), 0x44),
        (AttributeEditor("er_strength", "Strength", "力气"), 0x48),
        (AttributeEditor("er_dexterity", "Dexterity", "灵巧"), 0x4C),
        (AttributeEditor("er_intelligence", "Intelligence", "智力"), 0x50),
        (AttributeEditor("er_faith", "Faith", "信仰"), 0x54),
        (AttributeEditor("er_arcane", "Arcane", "感应"), 0x58),
        (new("er_level", "Set level / 设置等级",
            "Changes only your level. The game may autosave a level that conflicts with your attributes. / 仅修改等级。若与属性不匹配，游戏仍可能自动保存。",
            "", false, "Attributes / 属性", ChoiceValueKey: "Level / 等级", Number: new(1, 713, 50)), 0x68)
    ];

    private static FeatureDefinition AttributeEditor(string id, string name, string chinese) =>
        new(id, $"Set {name} / 设置{chinese}",
            "Changes only this base attribute. Your level stays the same and the game may autosave a mismatch. / 仅修改此项基础属性，等级不变。若与等级不匹配，游戏仍可能自动保存。",
            "", false, "Attributes / 属性", ChoiceValueKey: $"{name} / {chinese}", Number: new(1, 99, 20));

    private const string AnimationKey = "Animation speed (%) / 动作速度 (%)";
    internal static IReadOnlyList<FeatureDefinition> Editors { get; } =
    [
        new("er_add_runes", "Add runes / 增加卢恩",
            "Add this amount once. The game may autosave the new balance. The limit is 999,999,999 runes. / 一次增加指定数量的卢恩，余额上限为 999,999,999。游戏可能自动保存。",
            "", false, "Resources", ChoiceValueKey: "er_add_runes", Number: new(1, MaximumRunes, 10_000, Unit: "runes / 卢恩")),
        new("er_speed", "Player animation speed / 玩家动作速度",
            "Set your character's animation speed once. Apply 100 to restore normal speed. / 一次设置玩家动作速度。输入 100 并应用即可恢复正常速度。",
            "", false, "Resources", ChoiceValueKey: AnimationKey, Number: new(50, 200, 100, Unit: "%")),
        .. CharacterFields.Select(field => field.Definition)
    ];

    private (long Address, int Bits) AnimationTarget(CaptureResult capture)
    {
        var address = OwnedModule(capture, 0x28, "animation speed") + 0x17C8;
        var bits = Int32(address);
        var speed = BitConverter.Int32BitsToSingle(bits);
        if (!float.IsFinite(speed) || speed is < 0.01f or > 10f)
            throw new IOException("Elden Ring animation speed is outside the supported range. Wait for normal movement.");
        return (address, bits);
    }

    // Optional displays must not make unrelated controls depend on a missing editor target.
    private void ReadEditorValues(CaptureResult capture, Dictionary<string, string> values)
    {
        try
        {
            var speed = BitConverter.Int32BitsToSingle(AnimationTarget(capture).Bits);
            values[AnimationKey] = (speed * 100f).ToString("0.##", CultureInfo.InvariantCulture);
        }
        catch (Exception error) when (OptionalTargetError(error)) { }

        long data;
        try { data = MainPlayerData(capture); }
        catch (Exception error) when (OptionalTargetError(error)) { return; }
        foreach (var (definition, offset) in CharacterFields)
        {
            try
            {
                var value = Int32(data + offset);
                if (value >= definition.Number!.Minimum && value <= definition.Number.Maximum)
                    values[definition.ChoiceValueKey!] = value.ToString(CultureInfo.InvariantCulture);
            }
            catch (Exception error) when (OptionalTargetError(error)) { }
        }
    }

    internal EldenRingState SetEditor(EldenRingState expected, string feature, int value)
    {
        var editor = Editors.FirstOrDefault(item => item.Id == feature)
            ?? throw new ArgumentException("Unknown Elden Ring editor.", nameof(feature));
        var range = editor.Number!;
        if (value < range.Minimum || value > range.Maximum)
            throw new ArgumentOutOfRangeException(nameof(value), $"{editor.Name} requires a value from {range.Minimum} to {range.Maximum}.");

        // Compare and confirm the exact four bytes, including the floating-point animation multiplier.
        (long Address, int Bits) Target(CaptureResult capture)
        {
            if (feature == "er_speed") return AnimationTarget(capture);
            if (feature == "er_add_runes")
            {
                var runes = RuneTarget(capture);
                return (runes.Address, runes.Runes);
            }
            var field = CharacterFields.Single(item => item.Definition.Id == feature);
            var address = MainPlayerData(capture) + field.Offset;
            var current = Int32(address);
            if (current < range.Minimum || current > range.Maximum)
                throw new IOException($"Elden Ring {editor.ChoiceValueKey} is outside the supported range. Refresh your character.");
            return (address, current);
        }

        lock (gate)
        {
            var capture = CheckedCapture(expected);
            var before = Target(capture);
            var after = value;
            if (feature == "er_add_runes")
            {
                if (expected.Runes != before.Bits)
                    throw new IOException("Elden Ring rune balance changed. Refresh your balance before adding runes.");
                if (value > MaximumRunes - before.Bits)
                    throw new ArgumentOutOfRangeException(nameof(value), "Adding this amount would exceed 999,999,999 runes.");
                after = before.Bits + value;
            }
            else if (feature == "er_speed") after = BitConverter.SingleToInt32Bits(value / 100f);
            if (before.Bits == after) return WithStatusValues(capture);

            WriteValue(before.Address, BitConverter.GetBytes(after), () =>
            {
                if (Target(CheckedCapture(expected)) != before)
                    throw new IOException($"Elden Ring {editor.Name} target or value changed. Refresh before trying again.");
            });
            var result = CheckedCapture(expected);
            if (Target(result) != (before.Address, after))
                throw new IOException($"Elden Ring could not confirm {editor.Name}. Check the current value before repeating the action.");
            return WithStatusValues(result);
        }
    }
}
