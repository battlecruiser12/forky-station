using Content.Server.Chat.Systems;
using Content.Shared.Bed.Sleep;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared.Speech;
using Content.Shared.Speech.Muting;
using Content.Shared._Funkystation.Traits.Assorted;
using Content.Shared.Damage;
using Content.Shared.Damage.Systems;
using Content.Shared.DragDrop;
using Content.Shared.Eye.Blinding.Components;
using Content.Shared.StatusEffectNew;
using Robust.Shared.Random;
using Content.Shared.Interaction;
using Content.Shared.Tag;
using Robust.Shared.Prototypes;
using Content.Shared.Jittering;
using Content.Shared.Traits.Assorted;
using Robust.Shared.Player;
using Content.Shared.Hands.EntitySystems;
using Content.Shared._RMC14.Medical.IV;
using Content.Shared.Throwing;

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
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private DamageableSystem _damage = default!;
    [Dependency] private SharedIVDripSystem _ivdrip = default!;
    [Dependency] private EntityLookupSystem _entityLookup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private ThrowingSystem _throwing = default!;
    [Dependency] private SleepingSystem _sleepingSystem = default!;


    private const float UpdateInterval = 0.1f;
    private float _updateTimer;
    /// <summary>
    /// Tags used by the CheckTags method.
    /// </summary>
    private static readonly ProtoId<TagPrototype> syringetag = "Syringe";
    private static readonly ProtoId<TagPrototype> bloodpacktag = "Bloodpack";
    private static readonly ProtoId<TagPrototype> ivstandtag = "IVstand";
    private static readonly ProtoId<TagPrototype> otherneedletag = "Needle";
    private static readonly List<ProtoId<TagPrototype>> plushietags = ["Clothmade", "Payload"]; //

    private EntityUid injector; // The uid of the last entity that attempted to use a needle on the owner of the component
    private EntityUid needle; // The uid of the item used by injector in the attempt

    private readonly HashSet<Entity<IComponent>> _entities = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<NeedleAversionComponent, InteractUsingEvent>(TryAversion);
        SubscribeLocalEvent<NeedleAversionComponent, DragDropTargetEvent>(TryAversionIv);
        SubscribeLocalEvent<NeedleAversionComponent, ComponentStartup>(OnStartup);
    }

    private static void OnStartup(EntityUid uid, NeedleAversionComponent fear, ComponentStartup args)
    {
        fear.CooldownCounter = 0f;
        fear.RejectionPending = false;
    }

    /// <summary>
    ///  Updates the NeedleAversionSystem
    /// </summary>
    /// <param name="frameTime">Time in seconds covered by the current game tick.</param>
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
                        if (_random.NextFloat(1f) > 1 - fear.FaintChance)
                        {
                            TryFaint(uid);
                            fear.RejectionPending = false;
                            fear.CooldownCounter = 0f;
                            return;
                        }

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
    /// <param name="uid"> The unique ID of the player character. </param>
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
    /// Displays a popup to the player, and another to nearby players.
    /// </summary>
    /// <param name="uid"> The unique ID of the player character. </param>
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
    /// Return false if the player is unconscious or if a cooldown is active. Otherwise return true.
    /// </summary>
    /// <param name="uid"></param>
    /// <param name="fear"></param>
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
    /// <param name="all">Whether it should check if the item has all tags on the list (true), or at least one (false).</param>
    /// <returns></returns>
    private bool CheckTags(EntityUid item, List<ProtoId<TagPrototype>> tags, bool all)
    {
        if (all)
        {
            foreach (var tag in tags)
            {
                if (!_tags.HasTag(item, tag))
                    return false;
            }
            return true;
        }
        foreach (var tag in tags)
        {
            if (_tags.HasTag(item, tag))
                return true;
        }
        return false;
    }

    /// <summary>
    /// Returns true if there is at least one active instrument near the player, otherwise returns false.
    /// </summary>
    /// <param name="uid"> The unique ID of the player character.</param>
    /// <returns></returns>
    private bool CheckMusic(EntityUid uid)
    {
        var pos = _transform.GetMapCoordinates(uid);
        var comp = EntityManager.ComponentFactory.GetRegistration("ActiveInstrument");

        _entities.Clear();
        _entityLookup.GetEntitiesInRange(comp.Type, pos, 5, _entities);
        if (_entities.Count >= 1)
            return true;
        return false;
    }

    /// <summary>
    /// If the owner of the component is conscious and not blind, they react to the needle.
    /// </summary>
    /// <param name="uid"> The unique ID of the player character. </param>
    /// <param name="fear"> The instanced NeedleAversionComponent of the player character</param>
    /// <param name="args"> The event raised by interacting with the player character using an item. </param>
    private void TryAversion(EntityUid uid, NeedleAversionComponent fear, InteractUsingEvent args)
    {
        if (!CanReact(uid, fear)) // Return if the player is not able to react to an attempted injection at this time
            return;
        if (!CheckTags(args.Used, [syringetag, bloodpacktag, otherneedletag], false)) // Return if the item used is not a syringe or IV bag.
            return;

        fear.RejectionPending = true;
        injector = args.User;
        needle = args.Used;

        BaseReaction(uid);

    }
    /// <summary>
    ///  Same as TryAversion, but for IV stands
    /// </summary>
    /// <param name="uid"> The unique ID of the player character. </param>
    /// <param name="fear"> The instanced NeedleAversionComponent. </param>
    /// <param name="args"> The event raised by dragging and dropping an entity onto the player. </param>
    private void TryAversionIv(EntityUid uid, NeedleAversionComponent fear, DragDropTargetEvent args)
    {
        if (!CanReact(uid, fear))
            return;
        if (!CheckTags(args.Dragged, [ivstandtag], false))
            return;

        fear.RejectionPending = true;
        injector = args.User;
        needle = args.Dragged;

        BaseReaction(uid);

    }

    /// <summary>
    /// Puts the player character to sleep and displays popups.
    /// </summary>
    /// <param name="uid"></param>
    private void TryFaint(EntityUid uid)
    {
        _popup.PopupEntity(Loc.GetString("trait-needle-aversion-faint"), uid, uid, PopupType.Medium);

        _popup.PopupEntity(Loc.GetString("trait-needle-aversion-faint-others", ("target", uid)),
            uid,
            Filter.PvsExcept(uid),
            true,
            PopupType.MediumCaution);

        _sleepingSystem.TrySleeping(uid);
    }

    /// <summary>
    /// If the needle is still eligible for rejection, the chance of rejection is calculated,
    /// and then rejection is attempted.
    /// </summary>
    /// <param name="uid"> The unique ID of the player character. </param>
    /// <param name="fear"> The instanced NeedleAversionComponent.</param>
    private void RejectInjection(EntityUid uid, NeedleAversionComponent fear)
    {
        fear.RejectionChance = 0.9f;

        var blind = Comp<BlindableComponent>(uid);
        if ((_statusEffects.HasEffectComp<BlindnessStatusEffectComponent>(uid)) ||
            (_statusEffects
                .HasEffectComp<PermanentBlindnessComponent>(uid)) || blind.IsBlind)
            fear.RejectionChance -= 0.2f;

        var plushieHeld = false;
        foreach (var item in _hands.EnumerateHeld(uid))
        {
            if (CheckTags(item, plushietags, false))
                plushieHeld = true;
        }

        if (plushieHeld)
            fear.RejectionChance -= 0.2f;

        if (CheckMusic(uid))
            fear.RejectionChance -= 0.2f;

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

        if (CheckTags(needle, [syringetag, otherneedletag],false))
        {
            BaseRejection(uid);
            TryThrowNeedle(uid);
            _damage.TryChangeDamage(uid, damage);
        }

        else if (CheckTags(needle, [bloodpacktag], false))
        {
            BaseRejection(uid);
            TryThrowNeedle(uid);
        }

        else if (CheckTags(needle, [ivstandtag], false))
        {
            BaseRejection(uid);
            var ivdripComp = Comp<IVDripComponent>(needle);
            _ivdrip.AversionRip((needle, ivdripComp), null, true, false);
        }
    }

    /// <summary>
    /// Drops the needle to the floor and throws it.
    /// </summary>
    /// <param name="uid">The unique ID of the player character</param>
    private void TryThrowNeedle(EntityUid uid)
    {
        var playerPos = _transform.GetMapCoordinates(uid).Position;
        var injectorPos =  _transform.GetMapCoordinates(injector).Position;
        var direction = injectorPos - playerPos;
        _hands.TryDrop(injector, needle);
        _throwing.TryThrow(needle, direction, 10f, injector);
    }



}
