using System.Globalization;
using HappyCheats.Core.EldenRing;

namespace HappyCheats.Core;

/// <summary>Confirmed local effects. Requested toggles are restored by the shared client after session changes.</summary>
internal sealed class EldenRingSession : IDisposable
{
    internal interface IRuntime : IDisposable
    {
        EldenRingState Read();
        EldenRingState Refill(EldenRingState expected, bool health, bool fp, bool stamina);
        EldenRingState SetRunes(EldenRingState expected, int value);
        EldenRingState SetPlayerFlag(EldenRingState expected, string featureId, bool enabled);
        EldenRingState SetEditor(EldenRingState expected, string feature, int value);
        EldenRingState RefillExtra(EldenRingState expected, string feature);
        EldenRingState Position(EldenRingState expected, string feature);
        void ClearPositions();
        void ReleasePlayerFlags();
    }

    private readonly IRuntime runtime;
    private string context = "";
    private string session = Guid.NewGuid().ToString("N");
    private static readonly IReadOnlyDictionary<string, FeatureDefinition> Controls =
        EldenRingModule.Catalog.Features.ToDictionary(feature => feature.Id, StringComparer.Ordinal);
    private readonly HashSet<string> active = new(StringComparer.Ordinal);
    private bool disposed;
    private DateTime? lastPoll;
    internal Func<DateTime> Clock { get; set; } = () => DateTime.UtcNow;

    internal EldenRingSession(IRuntime runtime) => this.runtime = runtime;

    private EldenRingState Observe()
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        EldenRingState state;
        try { state = runtime.Read(); }
        catch (Exception error) { InvalidateAfterFailure(error); throw; }
        var now = Clock();
        if (!state.Ready || state.Context != context ||
            (lastPoll.HasValue && (now < lastPoll.Value || now - lastPoll.Value > TimeSpan.FromSeconds(4))))
        {
            Invalidate();
        }
        context = state.Ready ? state.Context : "";
        lastPoll = now;
        return state;
    }

    internal TrainerStatus Poll()
    {
        var state = Observe();
        if (!state.Ready || active.Count == 0) return Status(state);
        try { return RefreshEffects(state); }
        catch (EldenRingCharacterChangedException)
        {
            // Apply already invalidated the session. Keep the process and deferred flag
            // cleanup, but never present the pre-load snapshot or retry a partial operation.
            return Status(new(false, ""));
        }
    }

    private TrainerStatus RefreshEffects(EldenRingState state)
    {
        var values = state.ExtraValues;
        // A missing gauge can be temporary (e.g. a gear change). Ask the shared client to
        // keep that request pending without interrupting unrelated effects or bookmarks.
        if (active.RemoveWhere(id => values?.GetValueOrDefault("available_" + id) == "false") > 0)
            session = Guid.NewGuid().ToString("N");
        var health = active.Contains("er_health");
        var fp = active.Contains("er_fp");
        var stamina = active.Contains("er_stamina");
        if (health || fp || stamina) state = Apply(state, () => runtime.Refill(state, health, fp, stamina));
        foreach (var id in active)
        {
            // Readback already confirmed unchanged flag bits. Only reapply if the game cleared them.
            if (EldenRingMemory.IsPlayerFlag(id))
            {
                if (!state.FlagActive(id)) state = EnableFlag(state, id);
            }
            else if (id is not ("er_health" or "er_fp" or "er_stamina"))
                state = Apply(state, () => runtime.RefillExtra(state, id));
        }
        return Status(state with { ExtraValues = values });
    }

    internal TrainerStatus Command(TrainerStatus requested, string feature, bool? enabled)
    {
        ValidateCommand(feature, enabled);
        var state = Observe();
        // Off and Disable all must work even if the previous character has gone away.
        if (feature == "disable_all") { active.Clear(); runtime.ReleasePlayerFlags(); return Status(state); }
        if (enabled == false)
        {
            active.Remove(feature);
            if (EldenRingMemory.IsPlayerFlag(feature)) state = runtime.SetPlayerFlag(state, feature, false);
            return Status(state);
        }
        RequireCurrent(requested, state);
        var next = feature switch
        {
            "er_restore" => Apply(state, () => runtime.Refill(state, true, true, true)),
            "er_health" or "er_heal_once" => Apply(state, () => runtime.Refill(state, true, false, false)),
            "er_fp" or "er_fp_once" => Apply(state, () => runtime.Refill(state, false, true, false)),
            "er_stamina" or "er_stamina_once" => Apply(state, () => runtime.Refill(state, false, false, true)),
            _ when EldenRingMemory.IsPlayerFlag(feature) => EnableFlag(state, feature),
            _ when EldenRingMemory.PositionControls.Any(item => item.Id == feature) =>
                Apply(state, () => runtime.Position(state, feature)),
            _ => Apply(state, () => runtime.RefillExtra(state, feature))
        };
        if (enabled == true) active.Add(feature);
        return Status(next with { ExtraValues = state.ExtraValues });
    }

    private void RequireCurrent(TrainerStatus requested, EldenRingState state)
    {
        if (!state.Ready || requested.SessionId != session || !requested.Connected || !requested.Ready)
            throw new EldenRingCharacterChangedException();
    }

    internal TrainerStatus SetRunes(TrainerStatus requested, int value) => SetValue(requested, "er_runes", value);

    internal TrainerStatus SetValue(TrainerStatus requested, string feature, int value)
    {
        ValidateValue(feature, value);
        var state = Observe();
        RequireCurrent(requested, state);
        return Status(Apply(state, () => feature == "er_runes"
            ? runtime.SetRunes(state, value) : runtime.SetEditor(state, feature, value)));
    }

    internal static int ValidateValue(string feature, decimal value)
    {
        if (!Controls.TryGetValue(feature, out var definition) || definition.Number is not { } number)
            throw new ArgumentException("Unknown Elden Ring numeric control.");
        if (value < number.Minimum || value > number.Maximum || decimal.Truncate(value) != value)
            throw new ArgumentOutOfRangeException(nameof(value),
                $"Enter a whole number from {number.Minimum} to {number.Maximum}. / 请输入 {number.Minimum} 至 {number.Maximum} 的整数。");
        return decimal.ToInt32(value);
    }

    private EldenRingState EnableFlag(EldenRingState expected, string feature) => Apply(expected, () =>
    {
        var result = runtime.SetPlayerFlag(expected, feature, true);
        if (!result.FlagActive(feature))
            throw new IOException("Elden Ring player effect was not confirmed. Refresh before trying again.");
        return result;
    });

    private EldenRingState Apply(EldenRingState expected, Func<EldenRingState> operation)
    {
        try
        {
            var result = operation();
            if (!result.Ready || result.Context != expected.Context)
                throw new EldenRingCharacterChangedException();
            return result;
        }
        catch (EldenRingPositionUnavailableException) { throw; }
        catch (Exception error) { InvalidateAfterFailure(error); throw; }
    }

    internal static void ValidateCommand(string feature, bool? enabled)
    {
        if (feature == "disable_all")
        {
            if (enabled.HasValue) throw new ArgumentException("Disable all does not accept a toggle value.");
            return;
        }
        if (!Controls.TryGetValue(feature, out var definition) || definition.Number != null)
            throw new ArgumentException("Unknown Elden Ring control.");
        if (definition.IsToggle != enabled.HasValue)
            throw new ArgumentException(definition.IsToggle ? "An explicit Elden Ring toggle state is required."
                : "This Elden Ring action does not accept a toggle value.");
    }

    private TrainerStatus Status(EldenRingState state)
    {
        var values = new Dictionary<string, string>();
        if (state.Ready)
        {
            values["Health"] = Pair(state.Health, state.MaxHealth);
            values["FP"] = Pair(state.FP, state.MaxFP);
            values["er_stamina_value"] = Pair(state.Stamina, state.MaxStamina);
            if (state.Runes.HasValue) values["Runes / 卢恩"] = state.Runes.Value.ToString(CultureInfo.InvariantCulture);
            if (state.ExtraValues != null)
                foreach (var (key, value) in state.ExtraValues) values[key] = value;
        }
        var enabled = Controls.Values.Where(item => item.IsToggle).ToDictionary(item => item.Id,
            item => active.Contains(item.Id) && (!EldenRingMemory.IsPlayerFlag(item.Id) || state.FlagActive(item.Id)));
        return new TrainerStatus(true, state.Ready, state.Ready
            ? "Offline Elden Ring connected. Player controls are experimental; keep this page open."
            : "Offline Elden Ring connected. Load a living character to use controls.", session, enabled, values);
    }

    private static string Pair(int current, int maximum) => current.ToString(CultureInfo.InvariantCulture) + " / " + maximum.ToString(CultureInfo.InvariantCulture);
    private void Clear()
    {
        active.Clear();
        runtime.ClearPositions();
    }

    private void Invalidate()
    {
        Clear();
        context = "";
        session = Guid.NewGuid().ToString("N");
        runtime.ReleasePlayerFlags();
    }
    private void InvalidateAfterFailure(Exception operation)
    {
        try { Invalidate(); }
        catch (Exception cleanup)
        {
            throw new IOException(operation.Message + " Player effect cleanup also failed: " + cleanup.Message,
                new AggregateException(operation, cleanup));
        }
    }
    public void Dispose()
    {
        if (disposed) return;
        Clear(); disposed = true;
        try { runtime.ReleasePlayerFlags(); }
        finally { runtime.Dispose(); }
    }
}
