using System.ComponentModel;
using Content.Server.Chat.Systems;
using Content.Shared.Bed.Sleep;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared.Speech;
using Content.Shared.Speech.Muting;
using Content.Shared._Funkystation.Traits.Assorted;
using Content.Shared.StatusEffectNew;
using NetCord;
using Robust.Shared.Random;
using Content.Shared.Chemistry.Events;

namespace Content.Server._Funkystation.Traits.Assorted;

public sealed partial class NeedleAversionSystem : EntitySystem
{

    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private ChatSystem _chatSystem = default!;
    [Dependency] private MobStateSystem _mobstateSystem = default!;
    [Dependency] private StatusEffectsSystem _statusEffects = default!;
    [Dependency] private IRobustRandom _random = default!;

    public override void Initialize()
    {
        SubscribeLocalEvent<NeedleAversionComponent, BeforeInjectTargetEvent>(TryAversion);
    }
/// <summary>
/// If the owner of the component is conscious and not blind, make the owner scream and reject the needle.
/// </summary>
/// <param name="uid"> The unique ID of the player character. </param>
/// <param name="fear"> The instanced NeedleAversionComponent of the player character</param>
    private void TryAversion(EntityUid uid, NeedleAversionComponent fear, BeforeInjectTargetEvent args)
    {
        if (TryComp<SpeechComponent>(uid, out _) && !_statusEffects.HasEffectComp<MutedStatusEffectComponent>(uid))
            _chatSystem.TryEmoteWithChat(uid, "Scream");
    }

    private void RejectInjection(EntityUid uid, NeedleAversionComponent fear)
    {
    }


}
