using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;

public class TriggerRemoveComp : MonoBehaviour
{
    [Header("Delete Label")]
    public GameObject deleteLabelCanvas;
    public float labelHeightOffset = 0.2f;
    private Camera cam;

    private void Start()
    {
        if (deleteLabelCanvas != null) deleteLabelCanvas.SetActive(false);
        cam = Camera.main;
    }


    private void OnTriggerEnter(Collider other)
    {

        if (IsHeldComp(other))
        {
            CircuitComponent comp = GetHeldCircuitComponent(other);
            if (comp == null) return;

            Transform compTf = comp is JumperWireComponent ? other.transform : comp.transform;
            PositionTheLabel(compTf);
            if (deleteLabelCanvas != null) deleteLabelCanvas.SetActive(true);
        }
    }

    private void OnTriggerStay(Collider other)
    {
        CircuitComponent comp = GetHeldCircuitComponent(other);
        if (comp == null) return;


        Transform compTf = comp is JumperWireComponent ? other.transform : comp.transform;
        PositionTheLabel(compTf);

        XRGrabInteractable interactable = other.GetComponentInParent<XRGrabInteractable>();

        if (interactable != null && !interactable.isSelected)
        {
            RemoveComponent(comp.gameObject);
            if (deleteLabelCanvas != null) deleteLabelCanvas.SetActive(false);
        }

    }

    private void OnTriggerExit(Collider other)
    {
        if (deleteLabelCanvas != null) deleteLabelCanvas.SetActive(false);
    }

    private bool IsHeldComp(Collider other)
    {

        if(other.GetComponentInParent<CircuitComponent>() != null)
        {
            XRGrabInteractable interactable = other.GetComponentInParent<XRGrabInteractable>();
            return interactable != null && interactable.isSelected;
        }

        if (other.GetComponentInParent<PlugSnappable>() != null)
        {
            XRGrabInteractable interactable = other.GetComponentInParent<XRGrabInteractable>();
            return interactable != null && interactable.isSelected;
        }
        return false;
    }

    private CircuitComponent GetHeldCircuitComponent(Collider other)
    {
        // Check the plug first: a snapped plug is re-parented under the battery
        // SnapTarget, so GetComponentInParent<CircuitComponent>() would return the
        // battery instead of the jumper wire the player is actually holding.
        PlugSnappable plug = other.GetComponentInParent<PlugSnappable>();
        if (plug != null && plug.parentWire != null) return plug.parentWire;

        return other.GetComponentInParent<CircuitComponent>();
    }


    private void PositionTheLabel(Transform componentTf)
    {
        if (cam == null) cam = Camera.main;
        if (cam == null || deleteLabelCanvas == null) return;
        deleteLabelCanvas.transform.position = componentTf.position + labelHeightOffset * Vector3.up;
        deleteLabelCanvas.transform.LookAt(cam.transform);
        deleteLabelCanvas.transform.Rotate(0f, 180f, 0f);
    }

    private void RemoveComponent(GameObject comp)
    {
        CircuitComponent circuitComp = comp.GetComponent<CircuitComponent>();
        if (circuitComp == null) circuitComp = comp.GetComponentInChildren<CircuitComponent>();

        // Deleting a jumper wire always deletes the whole wire (both tips).
        if (circuitComp is JumperWireComponent wire)
        {
            if (!wire.isBeingDestroyed)
            {
                wire.ReleaseAndDestroy();
                AudioManager.instance?.PlayComponentDestroySound();
            }
            return;
        }

        BreadboardManager bbm = FindAnyObjectByType<BreadboardManager>();
        CircuitSolver solver = FindAnyObjectByType<CircuitSolver>();

        if (circuitComp != null)
        {
            // Any jumper wire snapped to this part must go with it, so a wire is
            // never left behind with one tip missing. Collect first because
            // destroying a wire changes the hierarchy.
            List<JumperWireComponent> attachedWires = new List<JumperWireComponent>();
            foreach (PlugSnappable plug in circuitComp.GetComponentsInChildren<PlugSnappable>(true))
            {
                if (plug != null && plug.parentWire != null && !attachedWires.Contains(plug.parentWire))
                    attachedWires.Add(plug.parentWire);
            }
            foreach (JumperWireComponent attachedWire in attachedWires)
            {
                if (attachedWire != null && !attachedWire.isBeingDestroyed)
                    attachedWire.ReleaseAndDestroy();
            }

            // Release any occupied breadboard holes
            if (bbm != null && circuitComp.legs != null)
            {
                foreach (ComponentLeg leg in circuitComp.legs)
                {
                    if (leg != null && !string.IsNullOrEmpty(leg.occupiedHoleKey))
                    {
                        bbm.ReleaseHole(leg.occupiedHoleKey);
                        leg.occupiedHoleKey = "";
                    }
                }
            }
            if (solver != null) solver.UnRegisterComponent(circuitComp);
        }

        Destroy(comp);
        AudioManager.instance?.PlayComponentDestroySound();
    }
}
