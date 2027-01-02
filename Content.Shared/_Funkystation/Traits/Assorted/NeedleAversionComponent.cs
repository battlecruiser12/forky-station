using System.Security.AccessControl;
using Content.Shared.FixedPoint;
using Robust.Shared.GameStates;



namespace Content.Shared._Funkystation.Traits.Assorted;

[RegisterComponent, NetworkedComponent]
public sealed partial class NeedleAversionComponent : Component
{
    [DataField]
    public float Cooldown = 2.5f;

    [DataField]
    public float FaintChance = 0.05f;

    [DataField, ViewVariables(VVAccess.ReadOnly)]
    public float CooldownCounter;

    [DataField, ViewVariables(VVAccess.ReadOnly)]
    public bool RejectionPending;

    [DataField, ViewVariables(VVAccess.ReadOnly)]
    public float RejectionOutcome;

    [DataField, ViewVariables(VVAccess.ReadOnly)]
    public float RejectionChance = 0.9f;


}
