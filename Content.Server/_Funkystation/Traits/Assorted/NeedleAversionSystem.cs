using System.ComponentModel;
using System.Linq;
using System.Runtime.CompilerServices;
using Content.Server.Chat.Systems;
using Content.Shared.Bed.Sleep;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared.Speech;
using Content.Shared.Speech.Muting;
using Content.Shared._Funkystation.Traits.Assorted;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Damage.Systems;
using Content.Shared.DragDrop;
using Content.Shared.Eye.Blinding.Components;
using Content.Shared.FixedPoint;
using Content.Shared.StatusEffectNew;
using NetCord;
using Robust.Shared.Random;
using Content.Shared.Interaction;
using Content.Shared.Tag;
using Robust.Shared.Prototypes;
using Content.Shared.Jittering;
using Content.Shared.Traits.Assorted;
using Robust.Shared.Player;
using Content.Shared.Hands.EntitySystems;
using Content.Shared._RMC14.Medical.IV;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Coordinates;
using Content.Shared.Fluids;


namespace Content.Server._Funkystation.Traits.Assorted;

public sealed partial class NeedleAversionSystem : EntitySystem
{

    [Robust.Shared.IoC.Dependency] private SharedPopupSystem _popup = default!;
    [Robust.Shared.IoC.Dependency] private ChatSystem _chatSystem = default!;
    [Robust.Shared.IoC.Dependency] private MobStateSystem _mobstateSystem = default!;
    [Robust.Shared.IoC.Dependency] private StatusEffectsSystem _statusEffects = default!;
    [Robust.Shared.IoC.Dependency] private IRobustRandom _random = default!;
    [Robust.Shared.IoC.Dependency] private TagSystem _tags = default!;
    [Robust.Shared.IoC.Dependency] private SharedJitteringSystem _jitter = default!;
    [Robust.Shared.IoC.Dependency] private SharedHandsSystem _hands = default!;
    [Robust.Shared.IoC.Dependency] private DamageableSystem _damage = default!;
    [Robust.Shared.IoC.Dependency] private SharedIVDripSystem _ivdrip = default!;
    [Robust.Shared.IoC.Dependency] private SharedPuddleSystem _puddle = default!;
    [Robust.Shared.IoC.Dependency] private SharedSolutionContainerSystem _solution = default!;

    private const float UpdateInterval = 0.1f;
    private float _updateTimer;
    private static readonly ProtoId<TagPrototype> needletag = "Syringe";
    private static readonly ProtoId<TagPrototype> bloodpacktag = "Bloodpack";
    private static readonly ProtoId<TagPrototype> ivstandtag = "IVstand";
    private static readonly ProtoId<TagPrototype> plushietag = "Plushie";
    private EntityUid injector; // The uid of the last entity that attempted to use a needle on the owner of the component
    private EntityUid needle; // The uid of the item used by injector in the attempt

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<NeedleAversionComponent, InteractUsingEvent>(TryAversion);
        SubscribeLocalEvent<NeedleAversionComponent, DragDropTargetEvent>(TryAversionIv);
        SubscribeLocalEvent<NeedleAversionComponent, ComponentStartup>(OnStartup);
    }

    public void OnStartup(EntityUid uid, NeedleAversionComponent fear, ComponentStartup args)
    {
        fear.CooldownCounter = 0f;
        fear.RejectionPending = false;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        _updateTimer += frameTime;

        while (_updateTimer >= UpdateInterval)
        {
            _updateTimer -= frameTime;

            var needleaversionQuery = EntityQueryEnumerator<NeedleAversionComponent>();
            while (needleaversionQuery.MoveNext(out var uid, out var fear))
            {
                if (fear.CooldownCounter >= fear.Cooldown)
                {
                    if (fear.RejectionPending)
                    {
                        RejectInjection(uid, fear);
                        fear.RejectionPending = false;
                        fear.CooldownCounter = 0f;
                    }
                }

                else if (fear.RejectionPending)
                        fear.CooldownCounter += UpdateInterval;
            }
        }
    }
    /// <summary>
    /// The initial reaction to an attempt at inserting a needle.
    /// </summary>
    /// <param name="uid"></param>
    /// <param name="fear"></param>
    private void BaseReaction(EntityUid uid)
    {
        _jitter.DoJitter(uid, TimeSpan.FromSeconds(5), true, 1, 10);

        _popup.PopupEntity(Loc.GetString("trait-needle-aversion-fear"), uid, uid, PopupType.LargeCaution);

        _popup.PopupEntity(Loc.GetString("trait-needle-aversion-others", ("target", uid)),
            uid,
            Filter.PvsExcept(uid),
            true,
            PopupType.MediumCaution);

        if (TryComp<SpeechComponent>(uid, out _) && (!_statusEffects.HasEffectComp<MutedStatusEffectComponent>(uid)))  // Checks that the owner of the component is capable of speech
            _chatSystem.TryEmoteWithChat(uid, "Scream");
    }
    /// <summary>
    /// Violently rejecting the needle.
    /// </summary>
    /// <param name="???"></param>
    private void BaseRejection(EntityUid uid)
    {
        _popup.PopupEntity(Loc.GetString("trait-needle-aversion-reject"), uid, uid, PopupType.LargeCaution);

        _popup.PopupEntity(Loc.GetString("trait-needle-aversion-reject-others", ("target", uid)),
            uid,
            Filter.PvsExcept(uid),
            true,
            PopupType.MediumCaution);
    }

    /// <summary>
    /// Checks if the player is currently able to react to an attempted injection
    /// </summary>
    /// <returns></returns>
    private bool CanReact(EntityUid uid, NeedleAversionComponent fear)
    {
        if ((_mobstateSystem.IsIncapacitated(uid) || TryComp<SleepingComponent>(uid, out _)) ||
            fear.CooldownCounter > 0)
            return false;
        return true;
    }
    /// <summary>
    /// Return true if item has any of the tags in tags.
    /// </summary>
    /// <param name="item">The item to be checked</param>
    /// <param name="tags">The list of tags to check.</param>
    /// <returns></returns>
    private bool CheckTags(EntityUid item, List<ProtoId<TagPrototype>> tags)
    {
        foreach (var tag in tags)
        {
            if (_tags.HasTag(item, tag))
                return true;
        }

        return false;
    }

    /// <summary>
/// If the owner of the component is conscious and not blind, they react to the needle.
/// </summary>
/// <param name="uid"> The unique ID of the player character. </param>
/// <param name="fear"> The instanced NeedleAversionComponent of the player character</param>
    private void TryAversion(EntityUid uid, NeedleAversionComponent fear, InteractUsingEvent args)
    {
        if (!CanReact(uid, fear))
            return;
        if (!CheckTags(args.Used, [needletag, bloodpacktag])) // Return if the item used is not a syringe or IV bag.
            return;
        fear.RejectionPending = true;
        injector = args.User;
        needle = args.Used;

        BaseReaction(uid);

    }

    private void TryAversionIv(EntityUid uid, NeedleAversionComponent fear, DragDropTargetEvent args)
    {
        if (!CanReact(uid, fear))
            return;
        if (!CheckTags(args.Dragged, [ivstandtag]))
            return;

        fear.RejectionPending = true;

        BaseReaction(uid);

    }

    /// <summary>
    ///
    /// </summary>
    /// <param name="uid"></param>
    /// <param name="fear"></param>
    private void RejectInjection(EntityUid uid, NeedleAversionComponent fear)
    {
        if (!CheckForNeedle(injector)) // Check if the injector is still holding the item used to inject.
            return;

        fear.RejectionChance = 0.9f;
        BlindableComponent blind = Comp<BlindableComponent>(uid);


        if ((_statusEffects.HasEffectComp<BlindnessStatusEffectComponent>(uid)) ||
            (_statusEffects
                .HasEffectComp<PermanentBlindnessComponent>(uid)) || blind.IsBlind)
            fear.RejectionChance -= 0.3f;

        foreach (var item in _hands.EnumerateHeld(uid))
        {
            if (CheckTags(item, [plushietag]))
                fear.RejectionChance -= 0.3f;
        }

        fear.RejectionOutcome = _random.NextFloat(1f);

        var damage = new DamageSpecifier
        {
            DamageDict =
            {
                { "Slash", 3 }
            }
        };

        if (fear.RejectionOutcome > fear.RejectionChance)
            return;

        if (CheckTags(needle, [needletag]))
        {
            BaseRejection(uid);
            _hands.TryDrop(injector, needle);
            _damage.TryChangeDamage(uid, damage);
            TrySpillSyringe();
        }

        else if (CheckTags(needle, [bloodpacktag]))
        {
            BaseRejection(uid);
            _hands.TryDrop(injector, needle);
            var packComp = Comp<BloodPackComponent>(uid);
            _ivdrip.AversionRipPack((needle, packComp), uid, true, true);
        }

        else if (CheckTags(needle, [ivstandtag]))
        {
            BaseRejection(uid);
            var ivdripComp = Comp<IVDripComponent>(uid);
            _ivdrip.AversionRip((needle, ivdripComp), uid, true, true);
        }


    }

    private void TrySpillSyringe()
    {
        if (!TryComp<InjectorComponent>(needle, out var solution))
            return;
        if (!_solution.TryGetSolution(needle, solution.SolutionName, out var solutionEntity, out var fluids))
            return;
        var drain = _solution.Drain(needle, solutionEntity.Value, fluids.Volume / 2);
        _puddle.TrySplashSpillAt(needle, Transform(injector).Coordinates, drain, out _);
    }

    private bool CheckForNeedle(EntityUid uid)
    {
        foreach (var held in _hands.EnumerateHeld(uid))
        {
            if (held == needle)
                return true;
        }

        return false;
    }



}
