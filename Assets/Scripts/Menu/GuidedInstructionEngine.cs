using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;

/// <summary>Which shop button the guided assistant should outline right now.</summary>
public enum GuidedShopTarget
{
    None,
    Category,
    Component,
    Value,
    Spawn,
    Close
}

/// <summary>
/// Yellow terminal dots shown on the circuit whiteboard schematic. The engine sets
/// these from the live circuit state so the dots always match the current placement
/// or jumper-wire connection the assistant is asking for.
/// </summary>
[System.Flags]
public enum GuidedDiagramHint
{
    None = 0,
    BatteryPositive = 1 << 0,
    BatteryNegative = 1 << 1,
    ResistorOuter = 1 << 2,
    ResistorInner = 1 << 3,
    LedAnode = 1 << 4,
    LedCathode = 1 << 5
}

/// <summary>
/// One live instruction snapshot produced by <see cref="GuidedInstructionEngine"/>.
/// The task / assistant panel shows Instruction as the main line and Detail as
/// supporting guidance. Shop fields drive the guided purchase order.
/// </summary>
public sealed class GuidedInstruction
{
    public int StepIndex;
    public string Instruction;
    public string Detail;
    public bool Completed;

    /// <summary>Per-step progress for the plan checklist. Recomputed from live lab state every refresh.</summary>
    public bool[] StepDone;

    // ---------------------------------------------------------------- guided shop policy
    // While the shop is open the controller disables categories/components that
    // are not the next needed part, and outlines the next button to click.

    /// <summary>Category that must be used next (valid while NeededComponentName is not empty).</summary>
    public ComponentCategory NeededCategory;

    /// <summary>Component that must be bought next. Empty when all parts are owned.</summary>
    public string NeededComponentName = "";

    /// <summary>Next shop action to outline. Only set while the shop is open.</summary>
    public GuidedShopTarget ShopTarget = GuidedShopTarget.None;

    /// <summary>Value index to outline for Value target; -2 means any value button.</summary>
    public int ShopTargetValueIndex = -1;

    /// <summary>Terminal dots to show on the whiteboard schematic for this step.</summary>
    public GuidedDiagramHint DiagramHint = GuidedDiagramHint.None;
}

/// <summary>
/// Deterministic, real-time guide for Experiment 01 ("Light the LED safely").
///
/// The guide reads the player's actual lab state on every refresh: shop selection,
/// owned parts, held/placed components, snapped jumper wires, battery switch and
/// measured LED state. It then gives the single most useful next action instead of
/// showing a fixed checklist that goes stale as soon as the player does something
/// different from the expected order.
/// </summary>
public sealed class GuidedInstructionEngine
{
    public const int StepCount = 5;

    public static readonly string[] PlanSteps =
    {
        "Buy and place the 5 V battery",
        "Buy and place the LED",
        "Buy and place the 330 \u03a9 resistor",
        "Buy and connect the 2 jumper wires",
        "Turn the battery on and check the LED"
    };

    private const float PreferredBatteryVoltage = 5f;
    private const float PreferredResistance = 330f;

    private sealed class Context
    {
        public CircuitSolver Solver;
        public BreadboardManager Breadboard;
        public ShopUI Shop;

        public BatteryComponent[] Batteries;
        public ResisterComponent[] Resistors;
        public LEDComponent[] Leds;
        public JumperWireComponent[] Wires;
        public CapacitorComponent[] Capacitors;

        public BatteryComponent Battery;
        public ResisterComponent Resistor;
        public LEDComponent Led;

        public bool BatteryPlaced;
        public bool AnyBlownLed;
        public bool AnyBurnedResistor;

        public bool HasAllParts => !NeedsBattery && !NeedsResistor && !NeedsLed && !NeedsWires;
        public bool NeedsBattery => Battery == null || !IsPreferredBattery(Battery);
        public bool NeedsResistor => Resistor == null || !IsPreferredResistor(Resistor);
        public bool NeedsLed => Led == null;
        public bool NeedsWires => Wires.Length < 2;
    }

    private sealed class WireInfo
    {
        public JumperWireComponent Wire;
        public ComponentLeg A;
        public ComponentLeg B;
        public bool Held;
    }

    public GuidedInstruction Evaluate()
    {
        Context c = BuildContext();
        GuidedInstruction result = EvaluateCore(c);
        // One stage per part (buy + place), then wiring, then the power check.
        result.StepIndex = Mathf.Clamp(ComputeStage(c), 0, StepCount - 1);
        result.StepDone = BuildStepDone(c, result);
        FillNeededPart(c, result);
        result.DiagramHint = ComputeDiagramHint(c, result);
        return result;
    }

    private int ComputeStage(Context c)
    {
        if (c.Battery == null || !c.BatteryPlaced) return 0;           // battery
        if (c.Led == null || !IsSnapped(c.Led)) return 1;              // LED
        if (c.Resistor == null || !IsSnapped(c.Resistor)) return 2;    // 330 ohm resistor
        if (!IsWiringComplete(c)) return 3;                            // jumper wires
        return 4;                                                      // power check
    }

    private GuidedInstruction EvaluateCore(Context c)
    {
        if (c.Shop != null && c.Shop.IsOpen)
            return DescribeShop(c);

        // If the player bought a component that will not work in this circuit,
        // first steer them to scrap it in the delete bin.
        GuidedInstruction disposal = DescribeDisposal(c);
        if (disposal != null) return disposal;

        // Interleaved flow: buy a part, then place it straight away, then buy the next.
        // 1) Battery — buy, then place.
        if (c.NeedsBattery)
            return DescribeMissingParts(c);

        bool batteryHeld = IsHeld(c.Battery.gameObject);
        if (batteryHeld)
        {
            return Msg(1, "Release the trigger.", "Drop the battery when the preview turns green.");
        }
        if (!c.BatteryPlaced)
        {
            return Msg(1, "Place the 5 volt battery.", "Grab it with the trigger and set it on a free strip.");
        }

        // 2) LED — buy, then place.
        if (c.NeedsLed)
            return DescribeMissingParts(c);

        if (!IsSnapped(c.Led))
        {
            if (IsSnapped(c.Resistor))
                return Msg(2, "Place the LED with one leg in the resistor's strip.", "Both legs go in together - the other leg goes into a free strip.");

            if (IsHeld(c.Led.gameObject))
                return Msg(2, "Separate the LED legs.", "Put each leg into a different free strip.");

            return Msg(2, "Place the LED.", "Grab it with the trigger near the battery.");
        }

        // 3) 330 ohm resistor — buy, then place.
        if (c.NeedsResistor)
            return DescribeMissingParts(c);

        if (!IsSnapped(c.Resistor))
        {
            if (IsHeld(c.Resistor.gameObject))
                return Msg(2, "Place the resistor with one leg in the LED's strip.", "Both legs go in together - the other leg goes into a free strip.");
            return Msg(2, "Place the 330 ohm resistor.", "Put it on the board next to the LED.");
        }

        // 4) Jumper wires — buy, then wire them in.
        if (c.NeedsWires)
            return DescribeMissingParts(c);

        GuidedInstruction wiring = DescribeWiring(c);
        return wiring;
    }

    // ------------------------------------------------------------------ guided shop policy

    private static void FillNeededPart(Context c, GuidedInstruction result)
    {
        if (result == null) return;

        if (c.NeedsBattery)
        {
            result.NeededCategory = ComponentCategory.Power;
            result.NeededComponentName = "Battery";
        }
        else if (c.NeedsLed)
        {
            result.NeededCategory = ComponentCategory.Active;
            result.NeededComponentName = "LED";
        }
        else if (c.NeedsResistor)
        {
            result.NeededCategory = ComponentCategory.Passive;
            result.NeededComponentName = "Resistor";
        }
        else if (c.NeedsWires)
        {
            result.NeededCategory = ComponentCategory.Wires;
            result.NeededComponentName = "Jumper Wire";
        }
        else
        {
            result.NeededComponentName = "";
        }
    }

    private static GuidedInstruction DescribeDisposal(Context c)
    {
        // Wrong battery value (anything other than 5 V).
        foreach (BatteryComponent battery in c.Batteries)
        {
            if (battery == null || IsPreferredBattery(battery)) continue;

            string volts = FormatVolts(battery.batteryVoltage);
            return Msg(0,
                "Throw the " + volts + " battery in the red delete bin.",
                "That battery is too strong for the LED.");
        }

        // Wrong resistor value (anything other than 330 ohm).
        foreach (ResisterComponent resistor in c.Resistors)
        {
            if (resistor == null || resistor.isOpen || IsPreferredResistor(resistor)) continue;

            string ohms = FormatOhms(resistor.nominalResistance);
            return Msg(0,
                "Throw the " + ohms + " resistor in the red delete bin.",
                "You need a 330 ohm resistor instead.");
        }

        // Components that do not belong in Experiment 01 at all.
        foreach (CapacitorComponent capacitor in c.Capacitors)
        {
            if (capacitor == null) continue;

            return Msg(0,
                "Throw the capacitor in the red delete bin.",
                "A capacitor is not used in this experiment.");
        }

        return null;
    }

    // ------------------------------------------------------------------ context / inventory

    private Context BuildContext()
    {
        Context c = new Context();
        c.Solver = Object.FindAnyObjectByType<CircuitSolver>();
        c.Breadboard = Object.FindAnyObjectByType<BreadboardManager>();
        c.Shop = Object.FindAnyObjectByType<ShopUI>();

        c.Batteries = Object.FindObjectsByType<BatteryComponent>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
        c.Resistors = Object.FindObjectsByType<ResisterComponent>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
        c.Leds = Object.FindObjectsByType<LEDComponent>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
        c.Wires = Object.FindObjectsByType<JumperWireComponent>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
        c.Capacitors = Object.FindObjectsByType<CapacitorComponent>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);

        foreach (LEDComponent led in c.Leds)
        {
            if (led != null && led.currentState == LEDComponent.LEDState.Blown) c.AnyBlownLed = true;
        }
        foreach (ResisterComponent resistor in c.Resistors)
        {
            if (resistor != null && resistor.isOpen) c.AnyBurnedResistor = true;
        }

        c.Battery = ChooseBattery(c);
        c.Resistor = ChooseResistor(c);
        c.Led = ChooseLed(c);
        c.BatteryPlaced = c.Battery != null && IsBatteryPlacedOnBoard(c.Battery);
        return c;
    }

    private static BatteryComponent ChooseBattery(Context c)
    {
        BatteryComponent best = null;
        float bestScore = float.MaxValue;

        foreach (BatteryComponent battery in c.Batteries)
        {
            if (battery == null) continue;

            float score = Mathf.Abs(battery.batteryVoltage - PreferredBatteryVoltage) * 10f;
            if (IsPreferredBattery(battery)) score -= 5000f;
            if (IsBatteryPlacedOnBoard(battery)) score -= 1000f;
            if (HasWireOnBattery(battery, c.Wires)) score -= 600f;
            if (IsHeld(battery.gameObject)) score -= 300f;

            if (score < bestScore || (Mathf.Approximately(score, bestScore) && best != null && battery.GetInstanceID() < best.GetInstanceID()))
            {
                best = battery;
                bestScore = score;
            }
        }
        return best;
    }

    private static ResisterComponent ChooseResistor(Context c)
    {
        ResisterComponent best = null;
        float bestScore = float.MaxValue;

        foreach (ResisterComponent resistor in c.Resistors)
        {
            if (resistor == null || resistor.isOpen) continue;

            float score = Mathf.Abs(resistor.nominalResistance - PreferredResistance) * 0.01f;
            if (IsPreferredResistor(resistor)) score -= 5000f;
            if (IsSnapped(resistor)) score -= 1000f;
            if (IsHeld(resistor.gameObject)) score -= 300f;

            if (score < bestScore || (Mathf.Approximately(score, bestScore) && best != null && resistor.GetInstanceID() < best.GetInstanceID()))
            {
                best = resistor;
                bestScore = score;
            }
        }
        return best;
    }

    private static LEDComponent ChooseLed(Context c)
    {
        LEDComponent best = null;
        float bestScore = float.MaxValue;

        foreach (LEDComponent led in c.Leds)
        {
            if (led == null || led.currentState == LEDComponent.LEDState.Blown) continue;

            float score = 0f;
            if (IsSnapped(led)) score -= 1000f;
            if (IsHeld(led.gameObject)) score -= 300f;

            if (score < bestScore || (Mathf.Approximately(score, bestScore) && best != null && led.GetInstanceID() < best.GetInstanceID()))
            {
                best = led;
                bestScore = score;
            }
        }
        return best;
    }

    private static bool HasWireOnBattery(BatteryComponent battery, JumperWireComponent[] wires)
    {
        if (battery == null || wires == null) return false;

        foreach (JumperWireComponent wire in wires)
        {
            if (wire == null || wire.legs == null) continue;
            foreach (ComponentLeg leg in wire.legs)
            {
                if (leg == null || leg.snapTarget == null) continue;
                if (leg.snapTarget.GetComponentInParent<BatteryComponent>() == battery) return true;
            }
        }
        return false;
    }

    // ------------------------------------------------------------------ missing parts / shop

    private static GuidedInstruction DescribeMissingParts(Context c)
    {
        string instruction;
        string detail;

        if (c.NeedsBattery)
        {
            instruction = "Open the shop.";
            detail = "Press B or Space to buy a 5 volt battery.";
        }
        else if (c.NeedsLed)
        {
            if (c.AnyBlownLed)
            {
                instruction = "Open the shop.";
                detail = "Your LED burned out and needs replacing.";
            }
            else
            {
                instruction = "Open the shop.";
                detail = "Press B or Space to buy an LED.";
            }
        }
        else if (c.NeedsResistor)
        {
            if (c.AnyBurnedResistor)
            {
                instruction = "Open the shop.";
                detail = "Your 330 ohm resistor burned out.";
            }
            else
            {
                instruction = "Open the shop.";
                detail = "Press B or Space to buy a 330 ohm resistor.";
            }
        }
        else
        {
            int missingWires = 2 - c.Wires.Length;
            if (missingWires == 1)
            {
                instruction = "Open the shop.";
                detail = "Press B or Space for 1 more wire.";
            }
            else
            {
                instruction = "Open the shop.";
                detail = "Press B or Space for 2 jumper wires. Use + to spawn both at once.";
            }
        }

        return Msg(0, instruction, detail);
    }

    private static GuidedInstruction DescribeShop(Context c)
    {
        ShopUI shop = c.Shop;
        ComponentEntrySO selected = shop != null ? shop.SelectedComponent : null;
        int desiredStep = c.HasAllParts ? 1 : 0;

        if (c.HasAllParts)
        {
            GuidedInstruction close = Msg(desiredStep,
                "Press B to close the shop.",
                "You have all four parts needed.");
            close.ShopTarget = GuidedShopTarget.Close;
            return close;
        }

        ComponentCategory neededCategory = NextCategoryEnum(c);
        string neededComponent = NextComponentName(c);

        // 1) Category not chosen yet (or a different category is open).
        if (shop == null || !shop.HasSelectedCategory || shop.SelectedCategory != neededCategory)
        {
            string category = neededCategory.ToString();
            GuidedInstruction categoryStep = Msg(desiredStep,
                "Select " + category + ".",
                "Follow the amber highlight on the left.");
            categoryStep.ShopTarget = GuidedShopTarget.Category;
            return categoryStep;
        }

        // 2) Category chosen, component not chosen yet.
        if (selected == null)
        {
            GuidedInstruction componentStep = Msg(desiredStep,
                "Select " + neededComponent + ".",
                "Follow the amber highlight in the list.");
            componentStep.ShopTarget = GuidedShopTarget.Component;
            return componentStep;
        }

        // 3) A different component in the same category was selected (e.g. Capacitor).
        if (!IsNeededComponent(selected, c))
        {
            GuidedInstruction fixComponent = Msg(desiredStep,
                "Select " + neededComponent + " instead.",
                "That part is not needed here.");
            fixComponent.ShopTarget = GuidedShopTarget.Component;
            return fixComponent;
        }

        string label = SelectedValueLabel(shop, selected, out float value);
        bool valueValid = SelectedValueValid(shop, selected);
        GameObject prefab = selected.prefab;

        bool isBattery = prefab != null && prefab.GetComponent<BatteryComponent>() != null;
        bool isResistor = prefab != null && prefab.GetComponent<ResisterComponent>() != null;
        bool isLed = prefab != null && prefab.GetComponent<LEDComponent>() != null;
        bool isWire = prefab != null && prefab.GetComponent<JumperWireComponent>() != null;

        if (isBattery)
        {
            int preferredIndex = FindValueIndex(selected, PreferredBatteryVoltage, 0.1f);
            if (!valueValid || Mathf.Abs(value - PreferredBatteryVoltage) > 0.1f)
            {
                GuidedInstruction valueStep = Msg(desiredStep,
                    "Select 5 volts.",
                    "Higher voltages can damage the LED.");
                valueStep.ShopTarget = GuidedShopTarget.Value;
                valueStep.ShopTargetValueIndex = preferredIndex;
                return valueStep;
            }

            GuidedInstruction spawnBattery = Msg(desiredStep,
                "Select Spawn.",
                "The shop closes after spawning the battery.");
            spawnBattery.ShopTarget = GuidedShopTarget.Spawn;
            return spawnBattery;
        }

        if (isResistor)
        {
            int preferredIndex = FindValueIndex(selected, PreferredResistance, 0.5f);
            if (!valueValid || Mathf.Abs(value - PreferredResistance) > 0.5f)
            {
                GuidedInstruction valueStep = Msg(desiredStep,
                    "Select 330 ohms.",
                    "This limits current to protect the LED.");
                valueStep.ShopTarget = GuidedShopTarget.Value;
                valueStep.ShopTargetValueIndex = preferredIndex;
                return valueStep;
            }

            GuidedInstruction spawnResistor = Msg(desiredStep,
                "Select Spawn.",
                "The shop closes after spawning the resistor.");
            spawnResistor.ShopTarget = GuidedShopTarget.Spawn;
            return spawnResistor;
        }

        if (isLed)
        {
            if (!valueValid)
            {
                GuidedInstruction pickAny = Msg(desiredStep,
                    "Pick any LED color.",
                    "Any color works in this circuit.");
                pickAny.ShopTarget = GuidedShopTarget.Value;
                pickAny.ShopTargetValueIndex = -2; // outline every value button
                return pickAny;
            }

            GuidedInstruction spawnLed = Msg(desiredStep,
                "Select Spawn.",
                "The shop closes after spawning the LED.");
            spawnLed.ShopTarget = GuidedShopTarget.Spawn;
            return spawnLed;
        }

        if (isWire)
        {
            GuidedInstruction spawnWire = Msg(desiredStep,
                "Select Spawn.",
                "The shop closes after spawning the wire.");
            spawnWire.ShopTarget = GuidedShopTarget.Spawn;
            return spawnWire;
        }

        GuidedInstruction closeShop = Msg(desiredStep,
            "Select " + neededComponent + " instead.",
            "That part is not needed here.");
        closeShop.ShopTarget = GuidedShopTarget.Component;
        return closeShop;
    }

    private static bool IsNeededComponent(ComponentEntrySO selected, Context c)
    {
        if (selected == null || selected.prefab == null) return false;
        GameObject prefab = selected.prefab;

        if (c.NeedsBattery) return prefab.GetComponent<BatteryComponent>() != null;
        if (c.NeedsLed) return prefab.GetComponent<LEDComponent>() != null;
        if (c.NeedsResistor) return prefab.GetComponent<ResisterComponent>() != null;
        return prefab.GetComponent<JumperWireComponent>() != null;
    }

    private static string NeededCategoryReason(Context c)
    {
        if (c.NeedsBattery) return "We need a 5v battery to power the circuit. Select Power, then Battery.";
        if (c.NeedsResistor) return "Now we need a 330 \u03a9 resistor to protect the LED. Select Passive, then Resistor.";
        if (c.NeedsLed) return "Next we need an LED. Select Active, then LED.";
        int missingWires = 2 - c.Wires.Length;
        return missingWires == 1
            ? "We still need 1 more jumper wire. Select Wires, then Jumper Wire."
            : "Finally we need 2 jumper wires. Select Wires, then Jumper Wire.";
    }

    private static string NeededComponentReason(Context c)
    {
        if (c.NeedsBattery) return "Battery is the only component we need from Power. The 5v value is the safe choice.";
        if (c.NeedsResistor) return "Resistor is the component that protects the LED. Capacitors are not needed here.";
        if (c.NeedsLed) return "LED is the component we need from Active. Any colour works.";
        int missingWires = 2 - c.Wires.Length;
        return missingWires == 1
            ? "Jumper Wire is the only component here. Spawn one more to reach 2 wires."
            : "Jumper Wire is the only component here. Spawn it once, then press B again for the second wire.";
    }

    private static int FindValueIndex(ComponentEntrySO entry, float target, float tolerance)
    {
        if (entry == null || entry.values == null) return -1;
        for (int i = 0; i < entry.values.Count; i++)
        {
            if (Mathf.Abs(entry.values[i] - target) <= tolerance) return i;
        }
        return -1;
    }

    private static bool SelectedValueValid(ShopUI shop, ComponentEntrySO selected)
    {
        if (selected == null || !selected.HasValues) return true;
        int index = shop.SelectedValueIndex;
        return index >= 0 && index < selected.values.Count && index < selected.valueLabels.Count;
    }

    private static string SelectedValueLabel(ShopUI shop, ComponentEntrySO selected, out float value)
    {
        value = 0f;
        if (selected == null || !selected.HasValues) return "";
        int index = shop.SelectedValueIndex;
        if (index < 0 || index >= selected.values.Count) return "";
        value = selected.values[index];
        return index < selected.valueLabels.Count ? selected.valueLabels[index] : "";
    }

    private static bool HasBatteryAtVoltage(Context c, float voltage)
    {
        foreach (BatteryComponent battery in c.Batteries)
        {
            if (battery != null && Mathf.Abs(battery.batteryVoltage - voltage) <= 0.1f) return true;
        }
        return false;
    }

    private static bool HasResistorAtValue(Context c, float resistance)
    {
        foreach (ResisterComponent resistor in c.Resistors)
        {
            if (resistor != null && !resistor.isOpen && Mathf.Abs(resistor.nominalResistance - resistance) <= 0.5f) return true;
        }
        return false;
    }

    private static string NextPartName(Context c)
    {
        if (c.NeedsBattery) return "a 5 V battery";
        if (c.NeedsResistor) return "a 330 Ω resistor";
        if (c.NeedsLed) return "an LED";
        if (c.NeedsWires) return "a jumper wire";
        return "the missing part";
    }

    private static ComponentCategory NextCategoryEnum(Context c)
    {
        if (c.NeedsBattery) return ComponentCategory.Power;
        if (c.NeedsLed) return ComponentCategory.Active;
        if (c.NeedsResistor) return ComponentCategory.Passive;
        return ComponentCategory.Wires;
    }

    private static string NextComponentName(Context c)
    {
        if (c.NeedsBattery) return "Battery";
        if (c.NeedsLed) return "LED";
        if (c.NeedsResistor) return "Resistor";
        return "Jumper Wire";
    }

    private static string MissingSummary(Context c)
    {
        List<string> missing = new List<string>();
        if (c.NeedsBattery) missing.Add("a 5 V battery");
        if (c.NeedsResistor) missing.Add("a 330 Ω resistor");
        if (c.NeedsLed) missing.Add("an LED");
        if (c.NeedsWires)
        {
            int count = 2 - c.Wires.Length;
            missing.Add(count == 1 ? "1 jumper wire" : "2 jumper wires");
        }
        return string.Join(", ", missing);
    }

    private static bool IsPreferredBattery(BatteryComponent battery)
    {
        return battery != null && Mathf.Abs(battery.batteryVoltage - PreferredBatteryVoltage) <= 0.1f;
    }

    private static bool IsPreferredResistor(ResisterComponent resistor)
    {
        return resistor != null && Mathf.Abs(resistor.nominalResistance - PreferredResistance) <= 1f;
    }

    private bool[] BuildStepDone(Context c, GuidedInstruction result)
    {
        bool ledPlaced = c.Led != null && IsSnapped(c.Led);
        bool resistorPlaced = c.Resistor != null && IsSnapped(c.Resistor);
        bool wiringDone = IsWiringComplete(c);
        bool glowing = result != null && result.Completed;

        return new[]
        {
            c.Battery != null && c.BatteryPlaced,
            ledPlaced,
            resistorPlaced,
            wiringDone,
            glowing
        };
    }

    private bool IsWiringComplete(Context c)
    {
        if (!c.HasAllParts || c.Battery == null || c.Led == null || c.Resistor == null) return false;
        if (!c.BatteryPlaced || !IsSnapped(c.Led) || !IsSnapped(c.Resistor)) return false;

        LEDComponent led = c.Led;
        ResisterComponent resistor = c.Resistor;
        BatteryComponent battery = c.Battery;
        if (led.legs == null || led.legs.Length < 2 || resistor.legs == null || resistor.legs.Length < 2) return false;
        if (battery.legs == null || battery.legs.Length < 2) return false;

        if (c.Solver != null) c.Solver.Solve();

        Node ledA = led.legs[0].node;
        Node ledC = led.legs[1].node;
        Node r0 = resistor.legs[0].node;
        Node r1 = resistor.legs[1].node;
        Node battPos = battery.legs[0].node;
        Node battNeg = battery.legs[1].node;

        if (ledA == null || ledC == null || r0 == null || r1 == null || battPos == null || battNeg == null) return false;
        if (ledA == ledC || r0 == r1) return false;

        bool sharesCathode = ledC == r0 || ledC == r1;
        bool sharesAnode = ledA == r0 || ledA == r1;

        if (sharesCathode == sharesAnode) return false;

        if (sharesCathode)
            return battPos == ledA && battNeg == (ledC == r0 ? r1 : r0);

        return battPos == (ledA == r0 ? r1 : r0) && battNeg == ledC;
    }

    // ------------------------------------------------------------------ whiteboard terminal dots

    private static GuidedDiagramHint ComputeDiagramHint(Context c, GuidedInstruction result)
    {
        if (result == null || result.Completed) return GuidedDiagramHint.None;
        if (c.Shop != null && c.Shop.IsOpen) return GuidedDiagramHint.None;
        if (c.AnyBlownLed || c.AnyBurnedResistor) return GuidedDiagramHint.None;

        // Dots follow the live workflow, stage by stage (buy a part, then place it).

        // Battery stage: highlight both battery terminals until the battery sits on the board.
        if (c.Battery == null) return GuidedDiagramHint.None;
        if (!c.BatteryPlaced)
            return GuidedDiagramHint.BatteryPositive | GuidedDiagramHint.BatteryNegative;

        // LED stage: highlight the LED legs while it is off the board.
        if (c.Led == null) return GuidedDiagramHint.None;
        bool ledPlaced = IsSnapped(c.Led);
        bool resistorPlaced = c.Resistor != null && IsSnapped(c.Resistor);
        if (!ledPlaced)
        {
            if (resistorPlaced)
                return GuidedDiagramHint.LedAnode | GuidedDiagramHint.LedCathode | GuidedDiagramHint.ResistorInner;
            return GuidedDiagramHint.LedAnode | GuidedDiagramHint.LedCathode;
        }

        // Resistor stage: highlight both resistor legs plus the LED leg it must share a strip with.
        if (c.Resistor == null) return GuidedDiagramHint.None;
        if (!resistorPlaced)
            return GuidedDiagramHint.ResistorOuter | GuidedDiagramHint.ResistorInner | GuidedDiagramHint.LedAnode;

        // Wiring stage: every wiring instruction carries its own dot hint.
        return result.DiagramHint;
    }

    // ------------------------------------------------------------------ wiring topology

    private static GuidedInstruction WMsg(string instruction, string detail, GuidedDiagramHint hint)
    {
        GuidedInstruction msg = Msg(3, instruction, detail);
        msg.DiagramHint = hint;
        return msg;
    }

    private static GuidedInstruction DescribeWiring(Context c)
    {
        LEDComponent led = c.Led;
        ResisterComponent resistor = c.Resistor;
        BatteryComponent battery = c.Battery;

        if (led.legs == null || led.legs.Length < 2 || resistor.legs == null || resistor.legs.Length < 2)
            return Msg(2, "Seat all parts firmly.", "One or more legs are not snapped in.");

        if (c.Solver != null) c.Solver.Solve();

        Node ledA = led.legs[0].node;   // anode (longer leg)
        Node ledC = led.legs[1].node;   // cathode (shorter leg)
        Node r0 = resistor.legs[0].node;
        Node r1 = resistor.legs[1].node;
        Node battPos = battery.legs != null && battery.legs.Length > 0 ? battery.legs[0].node : null;
        Node battNeg = battery.legs != null && battery.legs.Length > 1 ? battery.legs[1].node : null;

        if (ledA == null || ledC == null || r0 == null || r1 == null || battPos == null || battNeg == null)
            return Msg(2, "Seat all parts firmly.", "One or more legs are not snapped in.");

        if (ledA == ledC)
            return WMsg("Re-place the LED across two strips.", "Both LED legs are in the same strip.",
                GuidedDiagramHint.LedAnode | GuidedDiagramHint.LedCathode);

        if (r0 == r1)
            return WMsg("Re-place the resistor across two strips.", "Both resistor legs are in the same strip.",
                GuidedDiagramHint.ResistorOuter | GuidedDiagramHint.ResistorInner);

        bool sharesCathode = ledC == r0 || ledC == r1;
        bool sharesAnode = ledA == r0 || ledA == r1;

        if (!sharesCathode && !sharesAnode)
            return WMsg("Put the LED and the resistor on one shared strip.",
                "One LED leg and one resistor leg must sit in the same strip.",
                GuidedDiagramHint.LedAnode | GuidedDiagramHint.ResistorInner);

        if (sharesCathode && sharesAnode)
            return WMsg("Move the resistor to a free strip.",
                "The resistor currently sits in both LED strips.",
                GuidedDiagramHint.ResistorOuter | GuidedDiagramHint.ResistorInner);

        // The LED long leg (anode) must be the leg sharing the strip with the resistor,
        // exactly like the diagram: battery plus -> resistor -> LED -> battery minus.
        if (sharesCathode)
            return WMsg("Flip the LED around.",
                "Pull it out (hold trigger 1.5 s), turn it so the long leg shares the resistor strip, push it back in.",
                GuidedDiagramHint.LedAnode | GuidedDiagramHint.ResistorInner);

        Node posTarget = ledA == r0 ? r1 : r0;
        Node negTarget = ledC;
        string posDesc = "the resistor outer leg";
        string negDesc = "the LED short leg";
        string posKey = GetKey(ledA == r0 ? resistor.legs[1] : resistor.legs[0], c.Breadboard);
        string negKey = GetKey(led.legs[1], c.Breadboard);
        string sharedKey = GetKey(led.legs[0], c.Breadboard);

        GuidedDiagramHint posHint = GuidedDiagramHint.BatteryPositive | GuidedDiagramHint.ResistorOuter;
        GuidedDiagramHint negHint = GuidedDiagramHint.BatteryNegative | GuidedDiagramHint.LedCathode;

        bool posOK = battPos == posTarget;
        bool negOK = battNeg == negTarget;

        if (posOK && negOK)
            return DescribePowerCheck(c);

        List<WireInfo> wires = BuildWireInfos(c.Wires);
        WireInfo held = null;
        foreach (WireInfo info in wires)
        {
            if (info.Held) { held = info; break; }
        }
        if (held != null)
            return DescribeHeldWire(c, held, posOK, negOK, posDesc, negDesc, posKey, negKey, sharedKey,
                battPos, battNeg, posTarget, negTarget, posHint, negHint);

        // A wire with one end already seated is a common "half done" state.
        if (!posOK)
        {
            GuidedInstruction half = TryDescribeHalfAttached(c, wires, true, posDesc, posKey, posHint);
            if (half != null) return half;
        }
        if (!negOK)
        {
            GuidedInstruction half = TryDescribeHalfAttached(c, wires, false, negDesc, negKey, negHint);
            if (half != null) return half;
        }

        if (battPos == battNeg)
            return WMsg("Separate the battery wires.", "Battery plus and minus cannot share a strip.", posHint | negHint);

        if (!posOK)
        {
            if (battPos == negTarget)
            {
                if (battNeg == posTarget)
                    return WMsg("Move both jumper wires.", "Both jumpers are on the wrong ends.", posHint | negHint);
                return WMsg("Move the battery plus wire.", "It is plugged into the wrong end.", posHint);
            }
            if ((battPos == ledA || battPos == ledC) && battPos != posTarget)
                return WMsg("Move the battery plus wire.", "Take it off the shared strip between resistor and LED.", posHint);
            if (HasTerminalOnAnyWire(wires, true))
                return WMsg("Move the battery plus wire.", "It is plugged into the wrong strip.", posHint);
            return WMsg("Connect the battery plus terminal to " + posDesc + ".", "Use a jumper wire from the shop.", posHint);
        }

        if (battNeg == posTarget)
            return WMsg("Move the battery minus wire.", "It is plugged into the wrong end.", negHint);
        if ((battNeg == ledA || battNeg == ledC) && battNeg != negTarget)
            return WMsg("Move the battery minus wire.", "Take it off the shared strip between resistor and LED.", negHint);
        if (HasTerminalOnAnyWire(wires, false))
            return WMsg("Move the battery minus wire.", "It is plugged into the wrong strip.", negHint);
        return WMsg("Connect the battery minus terminal to " + negDesc + ".", "Use the second jumper wire.", negHint);
    }

    private static GuidedInstruction TryDescribeHalfAttached(Context c, List<WireInfo> wires, bool positiveTerminal,
        string targetDesc, string targetKey, GuidedDiagramHint hint)
    {
        foreach (WireInfo info in wires)
        {
            int kindA = EndKind(info.A, c.Breadboard, out string keyA);
            int kindB = EndKind(info.B, c.Breadboard, out string keyB);

            bool aSnapped = kindA != 0;
            bool bSnapped = kindB != 0;
            if (aSnapped == bSnapped) continue;

            int kind = aSnapped ? kindA : kindB;
            string key = aSnapped ? keyA : keyB;

            int terminalKind = positiveTerminal ? 1 : 2;
            if (kind == terminalKind)
                return WMsg("Finish the jumper wire.", "Place the loose end in the right strip.", hint);
            if (kind == 4 && key == targetKey)
                return WMsg("Finish the jumper wire.", "Place the loose end in the right strip.", hint);
        }
        return null;
    }

    private static bool HasTerminalOnAnyWire(List<WireInfo> wires, bool positiveTerminal)
    {
        int wanted = positiveTerminal ? 1 : 2;
        foreach (WireInfo info in wires)
        {
            if (EndKind(info.A, null, out _) == wanted || EndKind(info.B, null, out _) == wanted)
                return true;
        }
        return false;
    }

    private static GuidedInstruction DescribeHeldWire(Context c, WireInfo held, bool posOK, bool negOK,
        string posDesc, string negDesc, string posKey, string negKey, string sharedKey,
        Node battPos, Node battNeg, Node posTarget, Node negTarget,
        GuidedDiagramHint posHint, GuidedDiagramHint negHint)
    {
        int kindA = EndKind(held.A, c.Breadboard, out string keyA);
        int kindB = EndKind(held.B, c.Breadboard, out string keyB);

        bool aSnapped = kindA != 0;
        bool bSnapped = kindB != 0;

        GuidedDiagramHint missingHint = !posOK ? posHint : negHint;

        if (!aSnapped && !bSnapped)
            return WMsg("Plug onto the battery " + (!posOK ? "plus" : "minus") + " terminal.",
                "One end goes on the battery, the other into the matching strip.", missingHint);

        if (aSnapped != bSnapped)
        {
            int kind = aSnapped ? kindA : kindB;
            string key = aSnapped ? keyA : keyB;

            if (kind == 1) // battery + terminal
                return WMsg("Plug in the free end.", "Match the strip with " + posDesc + ".", posHint);

            if (kind == 2) // battery - terminal
                return WMsg("Plug in the free end.", "Match the strip with " + negDesc + ".", negHint);

            if (kind == 3)
                return WMsg("Move one end off the battery.", "Both ends cannot sit on the battery.", missingHint);

            if (kind == 4)
            {
                if (key == posKey)
                {
                    if (!posOK)
                        return WMsg("Plug onto the battery plus terminal.", "This finishes the connection to the battery.", posHint);
                    return WMsg("Connect to the battery minus terminal.", "Battery plus is already connected.", negHint);
                }
                if (key == negKey)
                {
                    if (!negOK)
                        return WMsg("Plug onto the battery minus terminal.", "This finishes the connection to the battery.", negHint);
                    return WMsg("Connect to the battery plus terminal.", "Battery minus is already connected.", posHint);
                }
                if (key == sharedKey)
                    return WMsg("Move off the shared strip.", "That strip joins the LED and resistor.", missingHint);
                return WMsg("Move the breadboard end.", "That jumper end is in the wrong strip.", missingHint);
            }
        }

        // Both ends are seated while the player holds the wire: give feedback tied to it.
        bool hasPos = kindA == 1 || kindB == 1;
        bool hasNeg = kindA == 2 || kindB == 2;

        if (hasPos && hasNeg)
            return WMsg("Move one end off the battery.", "Both ends cannot sit on the battery.", posHint | negHint);

        if (hasPos)
        {
            string boardKey = kindA == 1 ? keyB : keyA;
            if (boardKey == posKey && posOK)
                return WMsg("Connect to the battery minus terminal.", "Battery plus is already connected.", negHint);
            return WMsg("Move the battery plus wire.", "Its breadboard end is in the wrong strip.", posHint);
        }

        if (hasNeg)
        {
            string boardKey = kindA == 2 ? keyB : keyA;
            if (boardKey == negKey && negOK)
                return WMsg("Connect to the battery plus terminal.", "Battery minus is already connected.", posHint);
            return WMsg("Move the battery minus wire.", "Its breadboard end is in the wrong strip.", negHint);
        }

        if (battPos == battNeg)
            return WMsg("Separate the battery wires.", "Battery plus and minus cannot share a strip.", posHint | negHint);

        return WMsg("Move to a battery terminal.", "This jumper is not attached to the battery.", missingHint);
    }

    private static List<WireInfo> BuildWireInfos(JumperWireComponent[] wires)
    {
        List<WireInfo> list = new List<WireInfo>(wires.Length);
        foreach (JumperWireComponent wire in wires)
        {
            if (wire == null || wire.legs == null || wire.legs.Length < 2) continue;
            list.Add(new WireInfo
            {
                Wire = wire,
                A = wire.legs[0],
                B = wire.legs[1],
                Held = IsHeld(wire.gameObject)
            });
        }
        return list;
    }

    // kind: 0 = unsnapped, 1 = battery +, 2 = battery -, 3 = other target, 4 = breadboard hole
    private static int EndKind(ComponentLeg leg, BreadboardManager board, out string key)
    {
        key = null;
        if (leg == null || !leg.isSnapped) return 0;

        if (leg.snapTarget != null)
        {
            string targetKey = leg.snapTarget.nodeKey ?? "";
            key = targetKey;
            if (targetKey.StartsWith("battery_positive")) return 1;
            if (targetKey.StartsWith("battery_negative")) return 2;
            return 3;
        }

        if (leg.snappedRegion != null)
        {
            key = board != null ? GetKey(leg, board) : null;
            return 4;
        }
        return 0;
    }

    // ------------------------------------------------------------------ power / final check

    private static GuidedInstruction DescribePowerCheck(Context c)
    {
        if (!c.Battery.isPowerOn)
        {
            return Msg(4, "Lift and replace the battery.", "This switches the battery back on.");
        }

        if (c.Led.currentState == LEDComponent.LEDState.Glowing)
        {
            GuidedInstruction done = Msg(4, "Experiment complete.", "The LED is glowing safely.");
            done.Completed = true;
            return done;
        }

        float resistance = Mathf.Max(c.Resistor.resistance, 0.001f);
        float supply = c.Battery.batteryVoltage;
        float forward = Mathf.Max(0f, c.Led.forwardVoltage);
        float estimatedCurrent = Mathf.Max(0f, (supply - forward) / (resistance + Mathf.Max(c.Led.onResistance, 0.001f) + 0.5f));

        if (supply > forward && estimatedCurrent < c.Led.minGlowCurrent)
        {
            return Msg(4, "Use a 330 ohm resistor.", "The current resistor value is too high.");
        }

        return Msg(4, "Check your connections.", "The battery is on, but the LED is off.");
    }

    // ------------------------------------------------------------------ small helpers

    private static GuidedInstruction Msg(int stepIndex, string instruction, string detail)
    {
        return new GuidedInstruction
        {
            StepIndex = Mathf.Clamp(stepIndex, 0, StepCount - 1),
            Instruction = instruction,
            Detail = detail
        };
    }

    private static bool IsSnapped(CircuitComponent comp)
    {
        if (comp == null) return false;
        SnappableComponent snappable = comp.GetComponent<SnappableComponent>();
        return snappable != null && snappable.isPlaced;
    }

    private static bool IsHeld(GameObject go)
    {
        if (go == null) return false;
        XRGrabInteractable[] grabs = go.GetComponentsInChildren<XRGrabInteractable>(true);
        foreach (XRGrabInteractable grab in grabs)
        {
            if (grab != null && grab.isSelected) return true;
        }
        return false;
    }

    private static string GetKey(ComponentLeg leg, BreadboardManager board)
    {
        if (leg == null) return null;

        if (leg.snapTarget != null)
            return leg.snapTarget.nodeKey;

        GridRegion region = leg.snappedRegion;
        if (region == null || board == null || board.breadboardRoot == null) return null;

        Vector3 local = board.breadboardRoot.InverseTransformPoint(leg.transform.position);
        Vector3 rel = local - region.localOrigin;

        if (region.connectivityType == GridRegion.ConnectivityType.rowsConnected)
        {
            int col;
            if (region.isSegmentedCol)
            {
                col = 0;
                float minDistance = float.MaxValue;
                for (int i = 0; i < region.columns; i++)
                {
                    float distance = Mathf.Abs(rel.z - region.GetColumnXOffset(i));
                    if (distance < minDistance)
                    {
                        minDistance = distance;
                        col = i;
                    }
                }
            }
            else
            {
                col = Mathf.RoundToInt(rel.z / Mathf.Max(region.columnSpacing, 0.0001f));
                col = Mathf.Clamp(col, 0, region.columns - 1);
            }
            return region.regionName + "_col_" + col;
        }

        int row = Mathf.RoundToInt(rel.x / Mathf.Max(region.rowSpacing, 0.0001f));
        row = Mathf.Clamp(row, 0, region.rows - 1);
        return region.regionName + "_row" + row + "_rail";
    }

    private static bool IsBatteryPlacedOnBoard(BatteryComponent battery)
    {
        return battery != null && battery.IsPlacedOnBoard;
    }

    private static bool TryCalculateBounds(GameObject root, out Bounds bounds)
    {
        bool hasBounds = false;
        bounds = new Bounds(root != null ? root.transform.position : Vector3.zero, Vector3.zero);
        if (root == null) return false;

        Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
        foreach (Renderer renderer in renderers)
        {
            if (renderer == null || !renderer.enabled) continue;
            if (renderer is ParticleSystemRenderer || renderer is TrailRenderer || renderer is LineRenderer) continue;

            if (!hasBounds)
            {
                bounds = renderer.bounds;
                hasBounds = true;
            }
            else
            {
                bounds.Encapsulate(renderer.bounds);
            }
        }

        if (!hasBounds)
        {
            Collider[] colliders = root.GetComponentsInChildren<Collider>(true);
            foreach (Collider collider in colliders)
            {
                if (collider == null || !collider.enabled) continue;
                if (!hasBounds)
                {
                    bounds = collider.bounds;
                    hasBounds = true;
                }
                else
                {
                    bounds.Encapsulate(collider.bounds);
                }
            }
        }

        return hasBounds;
    }

    private static string FormatVolts(float volts)
    {
        return Mathf.Abs(volts - Mathf.Round(volts)) < 0.05f
            ? Mathf.RoundToInt(volts) + " V"
            : volts.ToString("0.0") + " V";
    }

    private static string FormatOhms(float ohms)
    {
        if (ohms >= 1000f)
            return (ohms / 1000f).ToString("0.#") + " kΩ";
        return Mathf.RoundToInt(ohms) + " Ω";
    }
}
