using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;

public class JumperWireComponent : CircuitComponent
{
    public PlugSnappable plugA;
    public PlugSnappable plugB;
    public float wireResistance = 0.0001f;
    private CircuitSolver solver;

    [System.NonSerialized] public bool isBeingDestroyed;

    private void Awake()
    {
        solver = FindAnyObjectByType<CircuitSolver>();

        legs = new ComponentLeg[2];
        if(plugA != null) legs[0] = plugA.leg;
        if(plugB != null) legs[1] = plugB.leg;
    }

    public override void Simulate(CircuitSolver solver)
    {
        if (!IsFullyConnected()) return;

        float current = GetVoltageDrop(0, 1) / wireResistance;
    }

    public override void Stamp(float[,] G, float[] I, List<Node> unknownNodes, float deltaTime)
    {
        //Node nodeA = legs[0].node;
        //Node nodeB = legs[1].node; 
        //float g = 1f / wireResistance;

        //int indexA = unknownNodes.IndexOf(nodeA); //we get -1 if node is not found in the list i.e, node is known
        //int indexB = unknownNodes.IndexOf(nodeB);


        ////situation 1: when both nodes are unknown
        //if (indexA >= 0 && indexB >= 0)
        //{
        //    G[indexA, indexA] += g;
        //    G[indexB, indexB] += g;
        //    G[indexA, indexB] -= g;
        //    G[indexB, indexA] -= g;
        //}
        ////situation 2: when A is known and B unknown
        //else if (indexA < 0 && indexB >= 0)
        //{
        //    G[indexB, indexB] += g;
        //    I[indexB] += g * nodeA.voltage;
        //}
        ////situation 3: when B is known and A unknown
        //else if (indexA >= 0 && indexB < 0)
        //{
        //    G[indexA, indexA] += g;
        //    I[indexA] += g * nodeB.voltage;
        //}
    }

    public override void ResetState()
    {
        //no reset needed
    }
    public override void UpdateState(float deltaTime, Dictionary<string, Node> nodeMap)
    {
        //no need to update
    }

    public override void SetValue(float value)
    {
        
    }

    public void OnPlugSnapped()
    {
        if(plugA != null && plugB != null && plugA.isSnapped && plugB.isSnapped)
        {
            if (solver != null) solver.RegisterComponent(this);
        }
        AudioManager.instance?.PlayAttachSound();
    }

    public void OnPlugUnsnapped()
    {
        if (solver != null) solver.UnRegisterComponent(this);
        AudioManager.instance?.PlayDetachSound();
    }

    /// <summary>
    /// Called when one of the plugs is destroyed from outside (for example the
    /// battery it is snapped to was deleted). A jumper wire must never survive
    /// with only one tip, so the whole wire is removed together with it.
    /// </summary>
    public void OnPlugDestroyed(PlugSnappable destroyedPlug)
    {
        if (isBeingDestroyed) return;
        ReleaseAndDestroy(destroyedPlug);
    }

    /// <summary>
    /// Releases both plugs (breadboard holes / battery snap targets), unregisters
    /// the wire from the solver and destroys the whole wire with both tips.
    /// </summary>
    public void ReleaseAndDestroy(PlugSnappable alreadyBeingDestroyed = null)
    {
        if (isBeingDestroyed) return;
        isBeingDestroyed = true;

        if (solver == null) solver = FindAnyObjectByType<CircuitSolver>();
        if (solver != null) solver.UnRegisterComponent(this);

        ReleasePlug(plugA);
        ReleasePlug(plugB);

        if (plugA != null && plugA != alreadyBeingDestroyed) Destroy(plugA.gameObject);
        if (plugB != null && plugB != alreadyBeingDestroyed) Destroy(plugB.gameObject);
        if (gameObject != null) Destroy(gameObject);
    }

    /// <summary>
    /// Frees everything a single plug occupies: its breadboard hole, a battery
    /// snap target, the held state and its leg references.
    /// </summary>
    public static void ReleasePlug(PlugSnappable plug)
    {
        if (plug == null) return;

        ComponentLeg leg = plug.leg;
        if (leg != null)
        {
            if (!string.IsNullOrEmpty(leg.occupiedHoleKey))
            {
                BreadboardManager bbm = plug.breadboardManager != null
                    ? plug.breadboardManager
                    : FindAnyObjectByType<BreadboardManager>();
                if (bbm != null) bbm.ReleaseHole(leg.occupiedHoleKey);
                leg.occupiedHoleKey = "";
            }

            if (leg.snapTarget != null && leg.snapTarget.isOccupied)
                leg.snapTarget.isOccupied = false;

            leg.ClearSnap();
        }

        if (plug.occupiedTarget != null)
        {
            if (plug.occupiedTarget.isOccupied) plug.occupiedTarget.isOccupied = false;
            plug.occupiedTarget = null;
        }

        plug.isSnapped = false;

        XRGrabInteractable grab = plug.GetComponent<XRGrabInteractable>();
        if (grab != null && grab.isSelected) grab.enabled = false;
    }
}
