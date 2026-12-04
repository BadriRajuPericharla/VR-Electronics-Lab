using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public abstract class CircuitComponent : MonoBehaviour
{
    public ComponentLeg[] legs;

    public virtual bool CanSnap => true;
    public abstract void Simulate(CircuitSolver solver);
    public abstract void Stamp(float[,] G, float[] I, List<Node> unknownNodes, float deltaTime);
    public abstract void UpdateState(float deltaTime, Dictionary<string, Node> nodeMap);
    public abstract void ResetState();
    public abstract void SetValue(float value);

    // Components that need more than a single number (for example an LED that
    // also needs a colour) can override this. The default keeps the old
    // behaviour for every other component.
    public virtual void SetValue(float value, int optionIndex)
    {
        SetValue(value);
    }

    public bool IsFullyConnected()
    {
        foreach(ComponentLeg leg in legs)
        {
            if(leg.node == null) return false;
        }
        return true;
    }

    protected float GetVoltageDrop(int legA, int legB)
    {
        if(legs.Length < 2)
        {
            return 0f;
        }

        if (legs[legA].node == null || legs[legB].node == null) return 0f;

        return legs[legA].node.voltage - legs[legB].node.voltage;
    }


}
