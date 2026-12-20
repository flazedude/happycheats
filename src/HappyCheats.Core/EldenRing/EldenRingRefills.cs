namespace HappyCheats.Core.EldenRing;

public sealed partial class EldenRingMemory
{
    private const string BuildupGroup = "Status buildup / 异常状态累积";
    // CSChrResistModule stores seven remaining resistances followed by seven maxima
    // in this order. Buildup is maximum minus remaining resistance.
    private static readonly FeatureDefinition[] ResistanceRefills =
    [
        ResistanceControl("er_resist_poison", "poison", "中毒"),
        ResistanceControl("er_resist_rot", "scarlet rot", "猩红腐败"),
        ResistanceControl("er_resist_bleed", "bleed", "出血"),
        ResistanceControl("er_resist_deathblight", "death blight", "咒死"),
        ResistanceControl("er_resist_frost", "frostbite", "冻伤"),
        ResistanceControl("er_resist_sleep", "sleep", "催眠"),
        ResistanceControl("er_resist_madness", "madness", "发狂")
    ];

    private static FeatureDefinition ResistanceControl(string id, string status, string chinese) =>
        new(id, $"Resist {status} / 抵抗{chinese}",
            $"Periodically clear {status} buildup. It can still trigger between refills. / 定期清除{chinese}累积值，两次补充之间仍可能触发。",
            "", true, BuildupGroup);

    internal static IReadOnlyList<FeatureDefinition> ExtraRefills { get; } =
    [
        new("er_poise", "Refill poise / 补满强韧度",
            "Periodically refill poise to its current maximum. Heavy hits can still stagger you. / 定期补满当前强韧度，重击仍可能使角色硬直。",
            "", true, "Resources"),
        .. ResistanceRefills,
        new("er_clear_buildup", "Clear all buildup / 清除全部累积值",
            "Clear all seven buildup gauges once. Active status effects may persist. / 一次清除七种异常状态累积值，已触发的效果可能继续生效。",
            "", false, BuildupGroup)
    ];

    private void ReadRefillAvailability(CaptureResult capture, Dictionary<string, string> values)
    {
        try { ReadPoise(OwnedModule(capture, 0x48, "poise")); }
        catch (Exception error) when (OptionalTargetError(error)) { values["available_er_poise"] = "false"; }
        long resistance;
        try { resistance = OwnedModule(capture, 0x20, "resistance"); }
        catch (Exception error) when (OptionalTargetError(error))
        {
            foreach (var control in ResistanceRefills) values["available_" + control.Id] = "false";
            return;
        }
        for (int i = 0; i < ResistanceRefills.Length; i++)
        {
            try { ReadResistance(resistance, i); }
            catch (Exception error) when (OptionalTargetError(error)) { values["available_" + ResistanceRefills[i].Id] = "false"; }
        }
    }

    internal EldenRingState RefillExtra(EldenRingState expected, string feature)
    {
        var poise = feature == "er_poise";
        var all = feature == "er_clear_buildup";
        var slot = Array.FindIndex(ResistanceRefills, f => f.Id == feature);
        if (!poise && !all && slot < 0) throw new ArgumentException("Unknown Elden Ring refill.", nameof(feature));

        lock (gate)
        {
            var capture = CheckedCapture(expected);
            var offset = poise ? 0x48 : 0x20;
            var name = poise ? "poise" : "resistance";
            var module = OwnedModule(capture, offset, name);
            CaptureResult CheckModule()
            {
                var fresh = CheckedCapture(expected);
                if (OwnedModule(fresh, offset, name) != module)
                    throw new IOException($"Elden Ring {name} data changed during refill. Refresh the character.");
                return fresh;
            }

            if (poise)
            {
                var (current, maximum) = ReadPoise(module);
                if (current == maximum) return capture.State;
                WriteValue(module + 0x10, BitConverter.GetBytes(maximum), () =>
                {
                    CheckModule();
                    if (ReadPoise(module).Maximum != maximum)
                        throw new IOException("Elden Ring maximum poise changed during refill. Check your equipment.");
                });
            }
            else
            {
                // Preflight all requested gauges before a one-shot clear. Single toggles only
                // need their own gauge. Recheck the live owner and maximum before each write.
                var first = all ? 0 : slot;
                var end = all ? ResistanceRefills.Length : slot + 1;
                List<(int Slot, int Maximum)> pending = [];
                for (var i = first; i < end; i++)
                {
                    var (current, maximum) = ReadResistance(module, i);
                    if (current < maximum) pending.Add((i, maximum));
                }
                if (pending.Count == 0) return capture.State;
                foreach (var (index, maximum) in pending)
                {
                    WriteValue(module + 0x10 + index * sizeof(int), BitConverter.GetBytes(maximum), () =>
                    {
                        CheckModule();
                        if (ReadResistance(module, index).Maximum != maximum)
                            throw new IOException("Elden Ring maximum resistance changed during refill. Check the status gauges.");
                    });
                }
            }
            // Like HP, these gauges can fall again immediately during combat.
            return CheckModule().State;
        }
    }

    private (int Current, int Maximum) ReadResistance(long module, int slot)
    {
        var current = Int32(module + 0x10 + slot * sizeof(int));
        var maximum = Int32(module + 0x2C + slot * sizeof(int));
        ValidateResource(current, maximum);
        return (current, maximum);
    }

    private (float Current, float Maximum) ReadPoise(long module)
    {
        var current = BitConverter.ToSingle(memory.Read(module + 0x10, 4));
        var maximum = BitConverter.ToSingle(memory.Read(module + 0x18, 4));
        if (!float.IsFinite(current) || !float.IsFinite(maximum) || current < 0 || current > maximum || maximum is <= 0 or > 100_000)
            throw new IOException("Elden Ring poise is outside the supported range. Check that your equipment provides poise.");
        return (current, maximum);
    }
}
