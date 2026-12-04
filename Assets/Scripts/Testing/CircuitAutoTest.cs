using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;

/// <summary>
/// Physical test harness for the circuit solver.
///
/// Setup:
///   1. Use a scene that already contains the breadboard (BreadboardWhole).
///   2. Put this on an empty GameObject.
///   3. Assign the Battery, Resistor, LED and JumperWire prefabs.
///   4. Press Play.
///
/// It builds a real series circuit on the breadboard:
///
///   battery + --jumper--> breadboard column A -- LED --+
///                                                       |
///                             breadboard column B -- resistor
///                                                       |
///   battery - --jumper--> breadboard column C ----------+
///
/// The LED and resistor are placed into real breadboard holes and snapped
/// through SnappableComponent.TrySnapAllLegs(). The battery is placed beside
/// the board and connected with two real jumper-wire prefabs, one plug on the
/// battery snap target and the other in a breadboard hole.
/// </summary>
public class CircuitAutoTest : MonoBehaviour
{
    [Header("Prefabs")]
    public GameObject batteryPrefab;
    public GameObject resistorPrefab;
    public GameObject ledPrefab;
    public GameObject jumperWirePrefab;

    [Header("Circuit Values")]
    public float batteryVoltage = 5f;
    public float resistance = 220f;
    public float ledForwardVoltage = 2f;
    public LEDComponent.LEDColorType ledColor = LEDComponent.LEDColorType.Red;

    [Header("Breadboard Placement")]
    [Tooltip("First column the harness is allowed to use. Columns are scanned from here.")]
    public int startColumn = 6;

    [Tooltip("Where the battery is placed, in breadboard-local space.")]
    public Vector3 batteryLocalOffset = new Vector3(-0.4f, 0.1f, 0f);

    public bool disableInteraction = true;
    public bool makePhysicsKinematic = true;

    [Header("Options")]
    public bool autoRunOnStart = true;
    public bool autoCreateSolver = true;

    private CircuitSolver solver;
    private BreadboardManager breadboardManager;
    private SnapTargetManager snapTargetManager;

    private GameObject root;
    private GameObject solverObject;
    private GameObject snapTargetObject;

    private LEDComponent testLed;
    private ResisterComponent testResistor;
    private BatteryComponent testBattery;

    private SnappableComponent testLedSnappable;
    private SnappableComponent testResistorSnappable;

    private GridRegion testRegion;
    private int baseRow;
    private int baseColumn;

    private const int RowOffsetLedAnode = 0;
    private const int ColumnOffsetLedAnode = 0;

    private const int RowOffsetLedCathode = 0;
    private const int ColumnOffsetLedCathode = 2;

    private const int RowOffsetResistorA = 2;
    private const int ColumnOffsetResistorA = 2;

    private const int RowOffsetResistorB = 2;
    private const int ColumnOffsetResistorB = 4;

    private const int RowOffsetVccWire = 1;
    private const int ColumnOffsetVccWire = 0;

    private const int RowOffsetGndWire = 1;
    private const int ColumnOffsetGndWire = 4;

    private IEnumerator Start()
    {
        if (!autoRunOnStart) yield break;

        // Let the scene's own Awake/Start methods (breadboard, solver) run first.
        yield return null;

        if (!EnsureSolver()) yield break;

        BuildCircuit();

        // Let the spawned prefabs run their Start() methods, then solve again
        // so the final state is based on a fully initialised circuit.
        yield return null;
        solver.Solve();
        yield return null;

        ReportResult();
    }

    [ContextMenu("Build Test Circuit")]
    public void BuildCircuit()
    {
        if (!Application.isPlaying)
        {
            Debug.LogWarning("[CircuitAutoTest] Enter Play Mode to build the test circuit.");
            return;
        }

        if (!ValidatePrefabs()) return;
        if (!EnsureSolver()) return;
        if (!EnsureBreadboard()) return;
        EnsureSnapTargetManager();

        CleanupRoot();
        root = new GameObject("CircuitAutoTest_Root");

        // Find a free block of holes before spawning anything.
        if (!TryFindFreeHoles(out testRegion, out baseRow, out baseColumn))
        {
            Debug.LogError("[CircuitAutoTest] Could not find six free breadboard holes. " +
                           "Use a clean test scene or increase startColumn.");
            return;
        }

        Debug.Log($"[CircuitAutoTest] Using {testRegion.regionName}, row {baseRow}, columns " +
                  $"{baseColumn}..{baseColumn + ColumnOffsetResistorB}.");

        // --- LED (rotated so its legs follow the breadboard columns) ---
        testLed = Spawn<LEDComponent>(ledPrefab, Vector3.zero, "TestLED");
        testLedSnappable = testLed != null ? testLed.GetComponent<SnappableComponent>() : null;

        if (testLed == null || testLedSnappable == null)
        {
            Debug.LogError("[CircuitAutoTest] The LED prefab needs LEDComponent + SnappableComponent.");
            return;
        }

        testLed.transform.rotation = Quaternion.Euler(0f, 90f, 0f);
        if (!PlaceOnBreadboard(testLedSnappable, testRegion,
                baseRow + RowOffsetLedAnode, baseColumn + ColumnOffsetLedAnode,
                baseRow + RowOffsetLedCathode, baseColumn + ColumnOffsetLedCathode))
        {
            Debug.LogError("[CircuitAutoTest] Could not snap the LED into the breadboard.");
            return;
        }

        // --- Resistor ---
        testResistor = Spawn<ResisterComponent>(resistorPrefab, Vector3.zero, "TestResistor");
        testResistorSnappable = testResistor != null ? testResistor.GetComponent<SnappableComponent>() : null;

        if (testResistor == null || testResistorSnappable == null)
        {
            Debug.LogError("[CircuitAutoTest] The resistor prefab needs ResisterComponent + SnappableComponent.");
            return;
        }

        if (!PlaceOnBreadboard(testResistorSnappable, testRegion,
                baseRow + RowOffsetResistorA, baseColumn + ColumnOffsetResistorA,
                baseRow + RowOffsetResistorB, baseColumn + ColumnOffsetResistorB))
        {
            Debug.LogError("[CircuitAutoTest] Could not snap the resistor into the breadboard.");
            return;
        }

        // --- Values ---
        testResistor.SetValue(resistance);

        testLed.SetValue(ledForwardVoltage);
        testLed.SetColorType(ledColor);

        if (disableInteraction)
        {
            DisableInteraction(testLed.gameObject);
            DisableInteraction(testResistor.gameObject);
        }

        // --- Battery (not a breadboard-grid component) ---
        Vector3 batteryPosition = breadboardManager.breadboardRoot.TransformPoint(batteryLocalOffset);
        testBattery = Spawn<BatteryComponent>(batteryPrefab, batteryPosition, "TestBattery");

        if (testBattery == null)
        {
            Debug.LogError("[CircuitAutoTest] The battery prefab needs BatteryComponent.");
            return;
        }

        PrepareBattery(testBattery);

        if (disableInteraction)
            DisableInteraction(testBattery.gameObject);

        // --- Register the snapped components ---
        solver.RegisterComponent(testBattery);
        solver.RegisterComponent(testResistor);
        solver.RegisterComponent(testLed);

        // --- Physical jumper wires ---
        SnapTarget batteryPositive = GetSnapTarget(testBattery, 0);
        SnapTarget batteryNegative = GetSnapTarget(testBattery, 1);

        if (batteryPositive == null || batteryNegative == null)
        {
            Debug.LogError("[CircuitAutoTest] The battery legs are missing their SnapTarget components.");
            return;
        }

        SpawnWire("TestWire_Vcc", batteryPositive,
            testRegion, baseRow + RowOffsetVccWire, baseColumn + ColumnOffsetVccWire);

        SpawnWire("TestWire_Gnd", batteryNegative,
            testRegion, baseRow + RowOffsetGndWire, baseColumn + ColumnOffsetGndWire);

        solver.Solve();

        Debug.Log($"[CircuitAutoTest] Built physically: {batteryVoltage}V -> LED {ledForwardVoltage}V " +
                  $"({ledColor}) -> {resistance} ohm.");
        Debug.Log($"[CircuitAutoTest] LED holes: {testLedSnappable.legs[0].occupiedHoleKey} (anode), " +
                  $"{testLedSnappable.legs[1].occupiedHoleKey} (cathode).");
        Debug.Log($"[CircuitAutoTest] Resistor holes: {testResistorSnappable.legs[0].occupiedHoleKey}, " +
                  $"{testResistorSnappable.legs[1].occupiedHoleKey}.");
    }

    private bool ValidatePrefabs()
    {
        if (batteryPrefab == null || resistorPrefab == null || ledPrefab == null || jumperWirePrefab == null)
        {
            Debug.LogError("[CircuitAutoTest] Assign the battery, resistor, LED and jumper-wire prefabs first.");
            return false;
        }

        return true;
    }

    private bool EnsureSolver()
    {
        if (solver == null) solver = FindAnyObjectByType<CircuitSolver>();

        if (solver == null && autoCreateSolver)
        {
            solverObject = new GameObject("CircuitSolver (AutoTest)");
            solver = solverObject.AddComponent<CircuitSolver>();
            Debug.Log("[CircuitAutoTest] No CircuitSolver found, created one automatically.");
        }

        if (solver == null)
        {
            Debug.LogError("[CircuitAutoTest] No CircuitSolver found in the scene.");
            return false;
        }

        if (breadboardManager != null) solver.breadboardManager = breadboardManager;

        return true;
    }

    private bool EnsureBreadboard()
    {
        if (breadboardManager == null) breadboardManager = FindAnyObjectByType<BreadboardManager>();

        if (breadboardManager == null)
        {
            Debug.LogError("[CircuitAutoTest] No BreadboardManager found. Add the BreadboardWhole prefab " +
                           "to the scene for physical placement.");
            return false;
        }

        if (breadboardManager.breadboardRoot == null ||
            breadboardManager.mainAreaUpper == null ||
            breadboardManager.mainAreaUpper.localBounds.size == Vector3.zero)
        {
            Debug.LogError("[CircuitAutoTest] The breadboard has not initialised yet. " +
                           "Make sure it is active and built after Play starts.");
            return false;
        }

        if (solver != null) solver.breadboardManager = breadboardManager;

        return true;
    }

    private void EnsureSnapTargetManager()
    {
        if (snapTargetManager == null) snapTargetManager = FindAnyObjectByType<SnapTargetManager>();

        if (snapTargetManager == null)
        {
            snapTargetObject = new GameObject("SnapTargetManager (AutoTest)");
            snapTargetManager = snapTargetObject.AddComponent<SnapTargetManager>();
            Debug.Log("[CircuitAutoTest] No SnapTargetManager found, created one automatically.");
        }

        if (snapTargetManager.SnapTargets == null)
            snapTargetManager.SnapTargets = new List<SnapTarget>();
    }

    private T Spawn<T>(GameObject prefab, Vector3 position, string name) where T : CircuitComponent
    {
        GameObject go = Instantiate(prefab, position, Quaternion.identity, root.transform);
        go.name = name;

        if (makePhysicsKinematic)
            MakeKinematic(go);

        T comp = go.GetComponent<T>();
        if (comp == null)
            Debug.LogError($"[CircuitAutoTest] {prefab.name} has no {typeof(T).Name} component.");

        return comp;
    }

    private bool PlaceOnBreadboard(SnappableComponent snappable, GridRegion region,
        int rowA, int colA, int rowB, int colB)
    {
        if (snappable == null || snappable.legs == null || snappable.legs.Length < 2)
            return false;

        // Position the leg tips exactly over the chosen holes. TrySnapAllLegs()
        // needs each leg inside a free hole's snap range and on a unique hole.
        snappable.legs[0].transform.position = HoleWorld(region, rowA, colA);
        snappable.legs[1].transform.position = HoleWorld(region, rowB, colB);

        if (!snappable.TrySnapAllLegs())
            return false;

        snappable.isPlaced = true;
        return true;
    }

    private void PrepareBattery(BatteryComponent battery)
    {
        battery.batteryVoltage = batteryVoltage;
        battery.isPowerOn = true;

        foreach (ComponentLeg leg in battery.legs)
        {
            if (leg == null) continue;

            SnapTarget target = leg.GetComponent<SnapTarget>();
            if (target != null && !snapTargetManager.SnapTargets.Contains(target))
                snapTargetManager.SnapTargets.Add(target);

            // BatteryComponent.OnPlaced() does this too, but doing it here makes
            // the harness independent of Start() ordering.
            leg.snapTarget = target;
            leg.snappedRegion = null;
            leg.isSnapped = true;
        }
    }

    private SnapTarget GetSnapTarget(BatteryComponent battery, int legIndex)
    {
        if (battery == null || battery.legs == null || legIndex >= battery.legs.Length)
            return null;

        ComponentLeg leg = battery.legs[legIndex];
        return leg != null ? leg.GetComponent<SnapTarget>() : null;
    }

    private void SpawnWire(string name, SnapTarget batteryTarget, GridRegion region, int row, int col)
    {
        if (batteryTarget == null)
            return;

        JumperWireComponent wire = Spawn<JumperWireComponent>(jumperWirePrefab, Vector3.zero, name);

        if (wire == null || wire.plugA == null || wire.plugB == null)
        {
            Debug.LogError("[CircuitAutoTest] The jumper-wire prefab needs a JumperWireComponent with plugA/plugB.");
            return;
        }

        AttachPlugToTarget(wire.plugA, batteryTarget);
        AttachPlugToHole(wire.plugB, region, row, col);

        // Registers the wire with the solver once both plugs are snapped.
        wire.OnPlugSnapped();
    }

    private void AttachPlugToTarget(PlugSnappable plug, SnapTarget target)
    {
        ComponentLeg leg = plug.leg;
        if (leg == null) return;

        leg.transform.position = target.transform.position;
        leg.snappedRegion = null;
        leg.snapTarget = target;
        leg.occupiedHoleKey = "";
        leg.isSnapped = true;

        plug.isSnapped = true;
        plug.occupiedTarget = target;
        target.isOccupied = true;
    }

    private void AttachPlugToHole(PlugSnappable plug, GridRegion region, int row, int col)
    {
        ComponentLeg leg = plug.leg;
        if (leg == null) return;

        string holeKey = HoleKey(region, row, col);

        leg.transform.position = HoleWorld(region, row, col);
        leg.snappedRegion = region;
        leg.snapTarget = null;
        leg.occupiedHoleKey = holeKey;
        leg.isSnapped = true;

        plug.isSnapped = true;
        plug.occupiedTarget = null;

        breadboardManager.OccupyHole(holeKey);
    }

    private bool TryFindFreeHoles(out GridRegion region, out int row, out int col)
    {
        GridRegion[] regions =
        {
            breadboardManager.mainAreaUpper,
            breadboardManager.mainAreaLower
        };

        foreach (GridRegion candidate in regions)
        {
            if (candidate == null) continue;

            int lastRow = candidate.rows - 3;
            int lastCol = candidate.columns - 5;

            for (int r = 0; r <= lastRow; r++)
            {
                for (int c = Mathf.Max(0, startColumn); c <= lastCol; c++)
                {
                    if (AreHolesFree(candidate, r, c))
                    {
                        region = candidate;
                        row = r;
                        col = c;
                        return true;
                    }
                }
            }
        }

        region = null;
        row = -1;
        col = -1;
        return false;
    }

    private bool AreHolesFree(GridRegion region, int row, int col)
    {
        return IsHoleFree(region, row + RowOffsetLedAnode, col + ColumnOffsetLedAnode)
            && IsHoleFree(region, row + RowOffsetLedCathode, col + ColumnOffsetLedCathode)
            && IsHoleFree(region, row + RowOffsetResistorA, col + ColumnOffsetResistorA)
            && IsHoleFree(region, row + RowOffsetResistorB, col + ColumnOffsetResistorB)
            && IsHoleFree(region, row + RowOffsetVccWire, col + ColumnOffsetVccWire)
            && IsHoleFree(region, row + RowOffsetGndWire, col + ColumnOffsetGndWire);
    }

    private bool IsHoleFree(GridRegion region, int row, int col)
    {
        if (row < 0 || row >= region.rows) return false;
        if (col < 0 || col >= region.columns) return false;

        return breadboardManager.TryGetSnapPoint(
            HoleWorld(region, row, col), out _, out _, out _);
    }

    private Vector3 HoleWorld(GridRegion region, int row, int col)
    {
        Vector3 local = new Vector3(
            region.localOrigin.x + row * region.rowSpacing,
            region.localOrigin.y,
            region.localOrigin.z + region.GetColumnXOffset(col));

        return breadboardManager.breadboardRoot.TransformPoint(local);
    }

    private string HoleKey(GridRegion region, int row, int col)
    {
        return $"{region.regionName}_{col}_{row}";
    }

    private void DisableInteraction(GameObject go)
    {
        SnappableComponent snappable = go.GetComponent<SnappableComponent>();
        if (snappable != null) snappable.enabled = false;

        XRGrabInteractable grab = go.GetComponent<XRGrabInteractable>();
        if (grab != null) grab.enabled = false;

        PlugSnappable plug = go.GetComponent<PlugSnappable>();
        if (plug != null) plug.enabled = false;
    }

    private void MakeKinematic(GameObject go)
    {
        Rigidbody[] bodies = go.GetComponentsInChildren<Rigidbody>(true);

        foreach (Rigidbody body in bodies)
        {
            body.useGravity = false;
            body.isKinematic = true;
        }
    }

    private void ReportResult()
    {
        if (testLed == null) return;

        bool physicallySnapped = testLedSnappable != null
            && testLedSnappable.isPlaced
            && testLedSnappable.legs != null
            && testLedSnappable.legs.Length >= 2
            && !string.IsNullOrEmpty(testLedSnappable.legs[0].occupiedHoleKey)
            && !string.IsNullOrEmpty(testLedSnappable.legs[1].occupiedHoleKey);

        float totalResistance = Mathf.Max(0.001f, resistance + testLed.onResistance);
        float expectedCurrent = Mathf.Max(0f, (batteryVoltage - ledForwardVoltage) / totalResistance);

        bool passed = testLed.currentState == LEDComponent.LEDState.Glowing
            && testLed.current > 0f;

        string snapInfo = physicallySnapped ? "physically snapped" : "NOT physically snapped";

        if (passed)
        {
            Debug.Log($"[CircuitAutoTest] PASS ({snapInfo}) - LED glowing, current = " +
                      $"{testLed.current * 1000f:F2} mA (expected ~{expectedCurrent * 1000f:F2} mA).");
        }
        else
        {
            Debug.LogWarning($"[CircuitAutoTest] FAIL ({snapInfo}) - LED state = {testLed.currentState}, " +
                             $"current = {testLed.current * 1000f:F2} mA " +
                             $"(expected ~{expectedCurrent * 1000f:F2} mA).");
        }
    }

    private void CleanupRoot()
    {
        if (root == null) return;

        // Unregister first so the solver does not keep references to objects
        // that are about to be destroyed.
        foreach (CircuitComponent comp in root.GetComponentsInChildren<CircuitComponent>(true))
        {
            if (solver != null) solver.UnRegisterComponent(comp);
        }

        Destroy(root);
        root = null;
    }

    private void OnDestroy()
    {
        CleanupRoot();
        if (solverObject != null) Destroy(solverObject);
        if (snapTargetObject != null) Destroy(snapTargetObject);
    }
}
