using System.ComponentModel;
using Content.Server.Chat.Systems;
using Content.Shared.Bed.Sleep;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared.Speech;
using Content.Shared.Speech.Muting;
using Content.Shared._Funkystation.Traits.Assorted;
using Content.Shared.Eye.Blinding.Components;
using Content.Shared.StatusEffectNew;
using NetCord;
using Robust.Shared.Random;
using Content.Shared.Interaction;
using Content.Shared.Tag;
using Robust.Shared.Prototypes;
using Content.Shared.Jittering;
using Content.Shared.Traits.Assorted;
using Robust.Shared.Player;

namespace Content.Server._Funkystation.Traits.Assorted;

public sealed partial class NeedleAversionSystem : EntitySystem
{

    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private ChatSystem _chatSystem = default!;
    [Dependency] private MobStateSystem _mobstateSystem = default!;
    [Dependency] private StatusEffectsSystem _statusEffects = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private TagSystem _tags = default!;
    [Dependency] private SharedJitteringSystem _jitter = default!;

    private static readonly ProtoId<TagPrototype> needletag = "Syringe";

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<NeedleAversionComponent, InteractUsingEvent>(TryAversion);
    }
/// <summary>
/// If the owner of the component is conscious and not blind, they react to needle.
/// </summary>
/// <param name="uid"> The unique ID of the player character. </param>
/// <param name="fear"> The instanced NeedleAversionComponent of the player character</param>
    private void TryAversion(EntityUid uid, NeedleAversionComponent fear, InteractUsingEvent args)
    {
        if (_mobstateSystem.IsIncapacitated(uid) || TryComp<SleepingComponent>(uid, out _)) // Checks if the owner of the component is conscious
            return;

        if (!_tags.HasTag(args.Used, needletag)) // Checks that the item used was a syringe.
            return;

        if ((_statusEffects.HasEffectComp<BlindnessStatusEffectComponent>(uid)) || (_statusEffects.HasEffectComp<PermanentBlindnessComponent>(uid))) // Makes sure that the target is not blinded
            return;

        _jitter.DoJitter(uid, TimeSpan.FromSeconds(5), false, 1, 10); // Applies a jitter for 5 seconds

        _popup.PopupEntity(Loc.GetString("trait-needle-aversion-fear"), uid, uid, PopupType.LargeCaution); // Shows a popup to the owner of the component

        _popup.PopupEntity(Loc.GetString("needle-aversion-others", ("target", args.Target)),
            args.Target,
            Filter.PvsExcept(args.Target),
            true,
            PopupType.MediumCaution); // Shows a popup to everyone else

        if (TryComp<SpeechComponent>(uid, out _) && (!_statusEffects.HasEffectComp<MutedStatusEffectComponent>(uid)))  // Checks that the owner of the component is capable of speech
            _chatSystem.TryEmoteWithChat(uid, "Scream");
    }

    private void RejectInjection(EntityUid uid, NeedleAversionComponent fear)
    {
    }


}
