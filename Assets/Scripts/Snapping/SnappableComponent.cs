using System.Collections;
using System.Collections.Generic;
using Unity.VisualScripting;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;

public class SnappableComponent : MonoBehaviour
{
    [Header("References")]
    public BreadboardManager breadboardManager;
    public SnapVisualizer[] snapVisualizers;

    [Header("Legs")]
    public ComponentLeg[] legs;

    public bool isPlaced = false;
    public float componentHeightOffset = 0.03f;
    private XRGrabInteractable xrGrab;


    private CircuitSolver solver;
    private CircuitComponent component;

    private float holdReleaseTime = 1.5f;
    private Coroutine holdCoroutine;
    private bool justHoldReleased = false;

    private Vector3[] legsOriginalLocalPositions;

    // The holes the green preview was showing for this frame. Using them at release
    // guarantees the part locks onto the previewed holes even if the hand moved
    // slightly between the preview frame and the release frame.
    private Vector3[] _previewSnapPoints;
    private GridRegion[] _previewRegions;
    private string[] _previewHoleKeys;
    private bool _hasSnapPreview;


    private void Awake()
    {
        if (breadboardManager == null) breadboardManager = FindAnyObjectByType<BreadboardManager>();

        snapVisualizers = FindObjectsByType<SnapVisualizer>(FindObjectsSortMode.None);

        solver = FindAnyObjectByType<CircuitSolver>();
        component = GetComponent<CircuitComponent>();    

        xrGrab = GetComponent<XRGrabInteractable>();

        xrGrab.selectEntered.AddListener(OnGrabbed);
        xrGrab.selectExited.AddListener(OnReleased);
        legsOriginalLocalPositions = new Vector3[legs.Length];

        for(int i = 0; i < legs.Length; i++)
        {
            legsOriginalLocalPositions[i] = legs[i].transform.localPosition;
        }
    }

    private void OnGrabbed(SelectEnterEventArgs args)
    {
        if (!isPlaced)
        {
            justHoldReleased = false;
        }

        if (isPlaced)
        {
            xrGrab.trackPosition = false;
            xrGrab.trackRotation = false;

            holdCoroutine = StartCoroutine(holdToRelease());
        }
    }

    private IEnumerator holdToRelease()
    {
        float timer = 0;

        while(timer < holdReleaseTime)
        {
            if (!xrGrab.isSelected) yield break;

            timer += Time.deltaTime;
            yield return null;
        }

        UnsnapComponent();
        
    }


    public void UnsnapComponent()
    {
        justHoldReleased = true;
        isPlaced = false;

        xrGrab.trackPosition = true;
        xrGrab.trackRotation = true;


        for(int i = 0; i < legs.Length; i++)
        {
            if (legs[i].occupiedHoleKey != "")
            {
                breadboardManager.ReleaseHole(legs[i].occupiedHoleKey);
                legs[i].occupiedHoleKey = "";
            }

            legs[i].transform.localPosition = legsOriginalLocalPositions[i];
            legs[i].ClearSnap();
        }

        if (component != null)
        {
            if (solver != null) solver.UnRegisterComponent(component);
            HapticController.instance?.TriggerHaptics(0.3f, 0.3f, xrGrab);
            AudioManager.instance?.PlayDetachSound();
        }
    }



    private void OnReleased(SelectExitEventArgs args)
    {
        if(holdCoroutine != null) StopCoroutine(holdCoroutine);

        if (isPlaced)
        {
            xrGrab.trackRotation = true;
            xrGrab.trackPosition = true;
        }

        for(int i = 0; i < legs.Length; i++)
        {
            snapVisualizers[i].Hide();
        }

        StartCoroutine(TrySnapNextFrame());
    }

    private bool TrySnapWithPreview()
    {
        if (!_hasSnapPreview || _previewSnapPoints == null || _previewRegions == null || _previewHoleKeys == null)
            return false;

        for (int i = 0; i < legs.Length; i++)
        {
            if (string.IsNullOrEmpty(_previewHoleKeys[i])) return false;
        }

        // The previewed hole may have been taken by someone else in the meantime.
        for (int i = 0; i < legs.Length; i++)
        {
            if (breadboardManager.IsHoleOccupied(_previewHoleKeys[i])) return false;
        }

        ApplySnap(_previewSnapPoints, _previewRegions, _previewHoleKeys);
        return true;
    }


    private IEnumerator TrySnapNextFrame()
    {
        yield return null;

        if (justHoldReleased)
        {
            justHoldReleased = false;
            yield break;
        }

        if(component != null && !component.CanSnap)
            yield break;

        // Prefer the exact holes the green preview was showing; only fall back to
        // a fresh lookup when no preview was captured.
        bool snapped = TrySnapWithPreview();
        if (!snapped) snapped = TrySnapAllLegs();
        _hasSnapPreview = false;

        if (snapped)
        {
            isPlaced = true;
            if (component != null)
            {

                if(component is BatteryComponent battery)
                {
                    battery.OnPlaced(); 
                }
                else
                {
                    if (solver != null) solver.RegisterComponent(component);
                    AudioManager.instance?.PlayAttachSound();
                }
            }

        }
    }



    public bool TrySnapAllLegs()
    {

        Vector3[] pendingSnapPoints = new Vector3[legs.Length];
        GridRegion[] pendingRegions = new GridRegion[legs.Length];
        string[] pendingHoleKeys = new string[legs.Length];

        HashSet<string> assignedHoles = new HashSet<string>();


        //checking and storing the leg data, if even one of them can't snap return false
        for (int i = 0;  i < legs.Length; i++)
        {
            if (!breadboardManager.TryGetSnapPoint(legs[i].transform.position, out pendingSnapPoints[i], out pendingRegions[i], out pendingHoleKeys[i]))
            {
                return false;
            }

            if(assignedHoles.Contains(pendingHoleKeys[i])) return false;

            assignedHoles.Add(pendingHoleKeys[i]);
        }

        ApplySnap(pendingSnapPoints, pendingRegions, pendingHoleKeys);
        return true;
    }

    private void ApplySnap(Vector3[] snapPoints, GridRegion[] regions, string[] holeKeys)
    {
        Vector3 midPoint = (snapPoints[0] + snapPoints[1]) / 2f;
        midPoint += Vector3.up * componentHeightOffset;
        transform.position = midPoint;
        transform.rotation = Quaternion.Euler(0f, transform.eulerAngles.y, 0f);

        for (int i = 0; i < legs.Length; i++)
        {
            legs[i].transform.position = snapPoints[i];
            legs[i].isSnapped = true;
            legs[i].snappedRegion = regions[i];
            legs[i].occupiedHoleKey = holeKeys[i];
            breadboardManager.OccupyHole(holeKeys[i]);
        }
    }


    private void Update()
    {
        if (isPlaced) return;
        if (!xrGrab.isSelected) return;

        if (snapVisualizers == null || snapVisualizers.Length != legs.Length)
            return;

        HashSet<string> targetedHoles = new HashSet<string>();

        Vector3[] snapPoints = new Vector3[legs.Length];
        GridRegion[] snapRegions = new GridRegion[legs.Length];
        string[] snapHoleKeys = new string[legs.Length];
        bool[] isLegValid = new bool[legs.Length];
        bool allLegsValid = true;

        for(int i = 0; i <legs.Length; i++)
        {
            if (breadboardManager.TryGetSnapPoint(legs[i].transform.position, out Vector3 snapPoint, out GridRegion snapRegion, out string holekey) && component.CanSnap)
            {
                if (targetedHoles.Contains(holekey))
                {
                    isLegValid[i] = false;
                    allLegsValid = false;
                }
                else
                {
                    isLegValid[i] = true;
                    targetedHoles.Add(holekey);
                    snapPoints[i] = snapPoint;
                    snapRegions[i] = snapRegion;
                    snapHoleKeys[i] = holekey;
                }
            }
            else
            {
                isLegValid[i] = false;
                allLegsValid = false;
            }
        }

        _hasSnapPreview = allLegsValid;
        if (allLegsValid)
        {
            if (_previewSnapPoints == null || _previewSnapPoints.Length != legs.Length)
            {
                _previewSnapPoints = new Vector3[legs.Length];
                _previewRegions = new GridRegion[legs.Length];
                _previewHoleKeys = new string[legs.Length];
            }
            for (int i = 0; i < legs.Length; i++)
            {
                _previewSnapPoints[i] = snapPoints[i];
                _previewRegions[i] = snapRegions[i];
                _previewHoleKeys[i] = snapHoleKeys[i];
                snapVisualizers[i].Show(snapPoints[i]);
            }
        }
        else
        {
            for (int i = 0; i < legs.Length; i++) snapVisualizers[i].Hide();
        }

    }

}
