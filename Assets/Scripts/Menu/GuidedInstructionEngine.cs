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
        "Get the parts from the shop",
        "Place the battery on the breadboard",
        "Place the LED and resistor on the breadboard",
        "Connect the two jumper wires",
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
        result.StepIndex = Mathf.Clamp(result.StepIndex, 0, StepCount - 1);
        result.StepDone = BuildStepDone(c, result);
        FillNeededPart(c, result);
        return result;
    }

    private GuidedInstruction EvaluateCore(Context c)
    {
        if (c.Shop != null && c.Shop.IsOpen)
            return DescribeShop(c);

        // If the player bought a component that will not work in this circuit,
        // first steer them to scrap it in the delete bin.
        GuidedInstruction disposal = DescribeDisposal(c);
        if (disposal != null) return disposal;

        if (!c.HasAllParts)
            return DescribeMissingParts(c);

        if (c.Battery == null)
            return DescribeMissingParts(c);

        bool batteryHeld = IsHeld(c.Battery.gameObject);
        if (batteryHeld)
        {
            return Msg(1, "Move the battery over an empty strip on the breadboard.",
                "Keep holding the trigger. The preview snaps upright into the free strip between the holes - green means free, red means blocked. Release the trigger to place it.");
        }
        if (!c.BatteryPlaced)
        {
            string batteryText = FormatVolts(c.Battery.batteryVoltage) + " battery";
            return Msg(1, "Pick up the " + batteryText + " and place it on the breadboard.",
                "Grab the battery by its body, hold it over the free strip of the breadboard until the hologram preview turns green, then release the trigger.");
        }

        bool ledPlaced = IsSnapped(c.Led);
        bool resistorPlaced = IsSnapped(c.Resistor);
        if (!ledPlaced || !resistorPlaced)
        {
            if (!ledPlaced)
            {
                if (IsHeld(c.Led.gameObject))
                {
                    return Msg(2, "Place the LED on the breadboard.",
                        "Push both legs into two free holes in the same row, then release the trigger. The longer leg is the anode.");
                }
                return Msg(2, "Battery is in place. Pick up the LED and place it on the breadboard.",
                    "Push both legs into two free holes in the same row, then release the trigger. The longer leg is the anode.");
            }

            string detail = IsHeld(c.Resistor.gameObject)
                ? "Push both legs into two free holes in the same row, then release the trigger."
                : "Pick it up and push both legs into two free holes in the same row, then release the trigger.";
            return Msg(2, IsHeld(c.Resistor.gameObject) ? "Place the resistor on the breadboard." : "Pick up the resistor and place it on the breadboard.", detail);
        }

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
        else if (c.NeedsResistor)
        {
            result.NeededCategory = ComponentCategory.Passive;
            result.NeededComponentName = "Resistor";
        }
        else if (c.NeedsLed)
        {
            result.NeededCategory = ComponentCategory.Active;
            result.NeededComponentName = "LED";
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
            string how = IsHeld(battery.gameObject)
                ? "You are holding it now - release it over the red delete bin to scrap it."
                : "Pick it up and drop it into the red delete bin (release the trigger over the bin).";
            return Msg(0,
                "That " + volts + " battery is too strong for this LED - it would destroy the circuit. We need the 5v battery.",
                how + " Then press B to open the shop and I will take you through the 5v battery.");
        }

        // Wrong resistor value (anything other than 330 ohm).
        foreach (ResisterComponent resistor in c.Resistors)
        {
            if (resistor == null || resistor.isOpen || IsPreferredResistor(resistor)) continue;

            string ohms = FormatOhms(resistor.nominalResistance);
            string why = resistor.nominalResistance < PreferredResistance
                ? "It is too small, so it lets too much current through and can burn the LED."
                : "It is too high, so it chokes the current and the LED will be dim or stay off.";
            string how = IsHeld(resistor.gameObject)
                ? "You are holding it now - release it over the red delete bin to scrap it."
                : "Pick it up and drop it into the red delete bin (release the trigger over the bin).";
            return Msg(0,
                "That " + ohms + " resistor is not right for this circuit - we need 330 \u03a9 to keep the LED current safe.",
                why + " " + how + " Then press B to open the shop and get the 330 \u03a9 resistor.");
        }

        // Components that do not belong in Experiment 01 at all.
        foreach (CapacitorComponent capacitor in c.Capacitors)
        {
            if (capacitor == null) continue;

            string how = IsHeld(capacitor.gameObject)
                ? "You are holding it now - release it over the red delete bin to scrap it."
                : "Pick it up and drop it into the red delete bin (release the trigger over the bin).";
            return Msg(0,
                "A capacitor is not part of this experiment. It would only clutter the circuit.",
                how + " This experiment needs a 5v battery, a 330 \u03a9 resistor, an LED and 2 jumper wires.");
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
            instruction = "We need a 5 V battery to start this experiment. Press B on your controller to open the shop.";
            detail = "On keyboard, press Space. Once the shop opens, I will walk you through exactly what to select.";
        }
        else if (c.NeedsResistor)
        {
            if (c.AnyBurnedResistor)
            {
                instruction = "The resistor is burned out. Press B to open the shop for a new 330 \u03a9 resistor.";
                detail = "On keyboard, press Space. Select Passive > Resistor > 330\u03a9 > Spawn, then remove the burned resistor from the board.";
            }
            else
            {
                instruction = "Good. Next we need a 330 \u03a9 resistor to protect the LED. Press B to open the shop.";
                detail = "On keyboard, press Space. I will show you which category, component and value to choose.";
            }
        }
        else if (c.NeedsLed)
        {
            if (c.AnyBlownLed)
            {
                instruction = "The LED is burned out. Press B to open the shop for a new LED.";
                detail = "On keyboard, press Space. Select Active > LED > any value > Spawn, then remove the burned LED from the board.";
            }
            else
            {
                instruction = "Next we need an LED to light up. Press B on your controller to open the shop.";
                detail = "On keyboard, press Space. Any LED colour works for this circuit - I will guide the clicks.";
            }
        }
        else
        {
            int missingWires = 2 - c.Wires.Length;
            instruction = missingWires == 1
                ? "We still need 1 more jumper wire. Press B on your controller to open the shop."
                : "Now we need 2 jumper wires to connect the circuit. Press B to open the shop.";
            detail = missingWires == 1
                ? "On keyboard, press Space. Select Wires > Jumper Wire > Spawn. You will have 2 wires in total."
                : "On keyboard, press Space. Select Wires > Jumper Wire > Spawn twice - the shop closes after each Spawn.";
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
                "We already have every part we need. Press B to close the shop and return to the breadboard.",
                "No more purchases are needed for this experiment. On keyboard, press Space.");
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
                "Select " + category + " on the left side of the shop.",
                NeededCategoryReason(c));
            categoryStep.ShopTarget = GuidedShopTarget.Category;
            return categoryStep;
        }

        // 2) Category chosen, component not chosen yet.
        if (selected == null)
        {
            GuidedInstruction componentStep = Msg(desiredStep,
                "Select " + neededComponent + " from the component list.",
                NeededComponentReason(c));
            componentStep.ShopTarget = GuidedShopTarget.Component;
            return componentStep;
        }

        // 3) A different component in the same category was selected (e.g. Capacitor).
        if (!IsNeededComponent(selected, c))
        {
            GuidedInstruction fixComponent = Msg(desiredStep,
                "That component is not needed. Select " + neededComponent + " instead.",
                NeededComponentReason(c));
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
                bool pickedWrong = valueValid;
                GuidedInstruction valueStep = Msg(desiredStep,
                    pickedWrong ? "Change the value to 5v." : "Select 5v from the value list.",
                    pickedWrong
                        ? "This battery is " + label + " - far too strong for this LED and it would burn it out. 5v is the safe choice."
                        : "We need the 5v battery. It keeps the current in a safe range for the LED.");
                valueStep.ShopTarget = GuidedShopTarget.Value;
                valueStep.ShopTargetValueIndex = preferredIndex;
                return valueStep;
            }

            GuidedInstruction spawnBattery = Msg(desiredStep,
                "Select Spawn to add the 5V battery.",
                "The shop closes after Spawn. Then pick up the battery and bring it to the breadboard.");
            spawnBattery.ShopTarget = GuidedShopTarget.Spawn;
            return spawnBattery;
        }

        if (isResistor)
        {
            int preferredIndex = FindValueIndex(selected, PreferredResistance, 0.5f);
            if (!valueValid || Mathf.Abs(value - PreferredResistance) > 0.5f)
            {
                bool pickedWrong = valueValid;
                string why = pickedWrong
                    ? (value < PreferredResistance
                        ? "This resistor is " + label + " - too small, so too much current flows and the LED can burn out. 330 \u03a9 is the safe value."
                        : "This resistor is " + label + " - too high, so the LED will be dim or stay off. 330 \u03a9 is the safe value.")
                    : "We need 330 \u03a9 to keep the LED current around 9 mA, safely below its limit.";
                GuidedInstruction valueStep = Msg(desiredStep,
                    pickedWrong ? "Change the value to 330\u03a9." : "Select 330\u03a9 from the value list.",
                    why);
                valueStep.ShopTarget = GuidedShopTarget.Value;
                valueStep.ShopTargetValueIndex = preferredIndex;
                return valueStep;
            }

            GuidedInstruction spawnResistor = Msg(desiredStep,
                "Select Spawn to add the 330\u03a9 resistor.",
                "The shop closes after Spawn. Then place the resistor on the breadboard next to the LED.");
            spawnResistor.ShopTarget = GuidedShopTarget.Spawn;
            return spawnResistor;
        }

        if (isLed)
        {
            if (!valueValid)
            {
                GuidedInstruction pickAny = Msg(desiredStep,
                    "Choose any LED value from the value list.",
                    "Any LED colour works safely with the 330 \u03a9 resistor. Pick one value, then select Spawn.");
                pickAny.ShopTarget = GuidedShopTarget.Value;
                pickAny.ShopTargetValueIndex = -2; // outline every value button
                return pickAny;
            }

            GuidedInstruction spawnLed = Msg(desiredStep,
                "Select Spawn to add the LED.",
                "The shop closes after Spawn. Then place the LED on the breadboard.");
            spawnLed.ShopTarget = GuidedShopTarget.Spawn;
            return spawnLed;
        }

        if (isWire)
        {
            GuidedInstruction spawnWire = Msg(desiredStep,
                "Select Spawn to add the jumper wire.",
                c.Wires.Length == 1
                    ? "You have 1 of 2 wires. The shop closes after Spawn - press B again for the second wire."
                    : "You need 2 jumper wires. The shop closes after Spawn, so press B again for the second wire.");
            spawnWire.ShopTarget = GuidedShopTarget.Spawn;
            return spawnWire;
        }

        GuidedInstruction closeShop = Msg(desiredStep,
            "Select " + neededComponent + " instead.",
            NeededComponentReason(c));
        closeShop.ShopTarget = GuidedShopTarget.Component;
        return closeShop;
    }

    private static bool IsNeededComponent(ComponentEntrySO selected, Context c)
    {
        if (selected == null || selected.prefab == null) return false;
        GameObject prefab = selected.prefab;

        if (c.NeedsBattery) return prefab.GetComponent<BatteryComponent>() != null;
        if (c.NeedsResistor) return prefab.GetComponent<ResisterComponent>() != null;
        if (c.NeedsLed) return prefab.GetComponent<LEDComponent>() != null;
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
        if (c.NeedsResistor) return ComponentCategory.Passive;
        if (c.NeedsLed) return ComponentCategory.Active;
        return ComponentCategory.Wires;
    }

    private static string NextComponentName(Context c)
    {
        if (c.NeedsBattery) return "Battery";
        if (c.NeedsResistor) return "Resistor";
        if (c.NeedsLed) return "LED";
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
            c.HasAllParts,
            c.Battery != null && c.BatteryPlaced,
            ledPlaced && resistorPlaced,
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

    // ------------------------------------------------------------------ wiring topology

    private static GuidedInstruction DescribeWiring(Context c)
    {
        LEDComponent led = c.Led;
        ResisterComponent resistor = c.Resistor;
        BatteryComponent battery = c.Battery;

        if (led.legs == null || led.legs.Length < 2 || resistor.legs == null || resistor.legs.Length < 2)
            return Msg(2, "Place the LED and resistor on the breadboard.", "Both parts need two legs seated in breadboard holes.");

        if (c.Solver != null) c.Solver.Solve();

        Node ledA = led.legs[0].node;
        Node ledC = led.legs[1].node;
        Node r0 = resistor.legs[0].node;
        Node r1 = resistor.legs[1].node;
        Node battPos = battery.legs != null && battery.legs.Length > 0 ? battery.legs[0].node : null;
        Node battNeg = battery.legs != null && battery.legs.Length > 1 ? battery.legs[1].node : null;

        if (ledA == null || ledC == null || r0 == null || r1 == null || battPos == null || battNeg == null)
            return Msg(2, "Seat the LED, resistor and battery firmly.", "Push every component leg and jumper plug in until it snaps into place.");

        if (ledA == ledC)
            return Msg(3, "Move one LED leg to a different column.", "Both LED legs are in the same connected strip. Its legs must bridge two different columns.");

        if (r0 == r1)
            return Msg(3, "Move one resistor leg to a different column.", "Both resistor legs are in the same connected strip. Its legs must bridge two different columns.");

        bool sharesCathode = ledC == r0 || ledC == r1;
        bool sharesAnode = ledA == r0 || ledA == r1;

        if (!sharesCathode && !sharesAnode)
        {
            return Msg(3, "Make the LED and resistor share a breadboard column.",
                "Move the resistor so one leg is in the same column as one of the LED's legs. Its other leg goes in a free column.");
        }
        if (sharesCathode && sharesAnode)
        {
            return Msg(3, "Move one resistor leg to a free column.",
                "The LED and resistor are across the same two columns, so they sit side by side. Move one leg so they connect one after the other.");
        }

        Node posTarget, negTarget;
        string posDesc, negDesc, posKey, negKey, sharedKey;
        if (sharesCathode)
        {
            posTarget = ledA;
            negTarget = ledC == r0 ? r1 : r0;
            posDesc = "the LED's anode (longer leg)";
            negDesc = "the resistor's free leg";
            posKey = GetKey(led.legs[0], c.Breadboard);
            negKey = GetKey(ledC == r0 ? resistor.legs[1] : resistor.legs[0], c.Breadboard);
            sharedKey = GetKey(led.legs[1], c.Breadboard);
        }
        else
        {
            posTarget = ledA == r0 ? r1 : r0;
            negTarget = ledC;
            posDesc = "the resistor's free leg";
            negDesc = "the LED's cathode (shorter leg)";
            posKey = GetKey(ledA == r0 ? resistor.legs[1] : resistor.legs[0], c.Breadboard);
            negKey = GetKey(led.legs[1], c.Breadboard);
            sharedKey = GetKey(led.legs[0], c.Breadboard);
        }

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
            return DescribeHeldWire(c, held, posOK, negOK, posDesc, negDesc, posKey, negKey, sharedKey, battPos, battNeg, posTarget, negTarget);

        // A wire with one end already seated is a common "half done" state.
        if (!posOK)
        {
            GuidedInstruction half = TryDescribeHalfAttached(c, wires, true, posDesc, posKey);
            if (half != null) return half;
        }
        if (!negOK)
        {
            GuidedInstruction half = TryDescribeHalfAttached(c, wires, false, negDesc, negKey);
            if (half != null) return half;
        }

        if (battPos == battNeg)
        {
            return Msg(3, "Separate the two battery connections.",
                "Battery + and battery - are connected to the same point. Wire battery + to " + posDesc + " and battery - to " + negDesc + ".");
        }

        if (!posOK)
        {
            if (battPos == negTarget)
            {
                if (battNeg == posTarget)
                {
                    return Msg(3, "Both jumpers are on the wrong ends.",
                        "Swap them: battery + goes to " + posDesc + ", and battery - goes to " + negDesc + ".");
                }
                return Msg(3, "The battery + jumper is on the wrong end.",
                    "Unplug its breadboard end (hold the trigger for 1.5 seconds) and move it to " + posDesc + ".");
            }
            if (battPos == ledC || battPos == ledA)
            {
                // Only report the junction when it is genuinely the shared middle node.
                if (battPos == ledA && sharesCathode && battPos != posTarget)
                {
                    return Msg(3, "Battery + is connected to the middle junction.",
                        "Move its breadboard end to " + posDesc + ".");
                }
                if (battPos == ledC && sharesAnode && battPos != posTarget)
                {
                    return Msg(3, "Battery + is connected to the middle junction.",
                        "Move its breadboard end to " + posDesc + ".");
                }
            }
            if (HasTerminalOnAnyWire(wires, true))
            {
                return Msg(3, "The battery + jumper is in the wrong column.",
                    "Move its breadboard end to " + posDesc + ".");
            }
            return Msg(3, "Connect battery + to " + posDesc + " with a jumper wire.",
                "Pick up a jumper wire. Snap one plug onto the battery + terminal and the other into the matching breadboard column.");
        }

        if (battNeg == posTarget)
        {
            return Msg(3, "The battery - jumper is on the wrong end.",
                "Unplug its breadboard end (hold the trigger for 1.5 seconds) and move it to " + negDesc + ".");
        }
        if ((battNeg == ledA && sharesCathode && battNeg != negTarget) || (battNeg == ledC && sharesAnode && battNeg != negTarget))
        {
            return Msg(3, "Battery - is connected to the middle junction.",
                "Move its breadboard end to " + negDesc + ".");
        }
        if (HasTerminalOnAnyWire(wires, false))
        {
            return Msg(3, "The battery - jumper is in the wrong column.",
                "Move its breadboard end to " + negDesc + ".");
        }
        return Msg(3, "Connect battery - to " + negDesc + " with a jumper wire.",
            "Pick up the second jumper wire. Snap one plug onto the battery - terminal and the other into the matching breadboard column.");
    }

    private static GuidedInstruction TryDescribeHalfAttached(Context c, List<WireInfo> wires, bool positiveTerminal, string targetDesc, string targetKey)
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
            {
                return Msg(3, "Finish the jumper on battery " + (positiveTerminal ? "+" : "-") + ".",
                    "Plug its free end into the column with " + targetDesc + ".");
            }
            if (kind == 4 && key == targetKey)
            {
                return Msg(3, "Finish the jumper in " + targetDesc + "'s column.",
                    "Plug its free end onto the battery " + (positiveTerminal ? "+" : "-") + " terminal.");
            }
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
        Node battPos, Node battNeg, Node posTarget, Node negTarget)
    {
        int kindA = EndKind(held.A, c.Breadboard, out string keyA);
        int kindB = EndKind(held.B, c.Breadboard, out string keyB);

        bool aSnapped = kindA != 0;
        bool bSnapped = kindB != 0;

        string missingDesc = !posOK ? posDesc : negDesc;
        string missingTerminal = !posOK ? "battery +" : "battery -";

        if (!aSnapped && !bSnapped)
        {
            return Msg(3, "Plug one end onto " + missingTerminal + " and the other into " + missingDesc + ".",
                "Keep holding the jumper wire and snap each plug into place.");
        }

        if (aSnapped != bSnapped)
        {
            int kind = aSnapped ? kindA : kindB;
            string key = aSnapped ? keyA : keyB;

            if (kind == 1) // battery + terminal
            {
                return Msg(3, "Plug the free end into " + posDesc + "'s column.",
                    "One end is already on battery +. Seat the other plug in the matching breadboard column.");
            }
            if (kind == 2) // battery - terminal
            {
                return Msg(3, "Plug the free end into " + negDesc + "'s column.",
                    "One end is already on battery -. Seat the other plug in the matching breadboard column.");
            }
            if (kind == 3)
            {
                return Msg(3, "Move this end to the breadboard.",
                    "Only one end should be on a battery terminal. Plug the free end into " + missingDesc + "'s column.");
            }
            if (kind == 4)
            {
                if (key == posKey)
                {
                    if (!posOK)
                        return Msg(3, "Plug the free end onto battery +.", "One end is already in the right breadboard column.");
                    return Msg(3, "Battery + is already connected.", "Let go of this wire. Next, connect battery - to " + negDesc + ".");
                }
                if (key == negKey)
                {
                    if (!negOK)
                        return Msg(3, "Plug the free end onto battery -.", "One end is already in the right breadboard column.");
                    return Msg(3, "Battery - is already connected.", "Let go of this wire. Next, connect battery + to " + posDesc + ".");
                }
                if (key == sharedKey)
                {
                    return Msg(3, "That column is the junction between the LED and resistor.",
                        "Let go of the free plug, hold the plugged end for 1.5 seconds to unplug it, then move it to " + posDesc + "'s column.");
                }
                return Msg(3, "Move this jumper's breadboard end to " + missingDesc + "'s column.",
                    "Let go of the free end, hold the plugged end for 1.5 seconds until it releases, then snap it into the matching column.");
            }
        }

        // Both ends are seated while the player holds the wire: it is currently
        // doing something, possibly the right thing. Give feedback tied to it.
        bool hasPos = kindA == 1 || kindB == 1;
        bool hasNeg = kindA == 2 || kindB == 2;

        if (hasPos && hasNeg)
        {
            return Msg(3, "Move one end to the breadboard.",
                "A jumper must connect a battery terminal to a component column, not connect battery + straight to battery -.");
        }
        if (hasPos)
        {
            string boardKey = kindA == 1 ? keyB : keyA;
            if (boardKey == posKey && posOK)
            {
                return Msg(3, "Battery + is already connected.", "Let go of this wire. Next, connect battery - to " + negDesc + ".");
            }
            return Msg(3, "This jumper on battery + is in the wrong place.",
                "Unplug its breadboard end and move it to " + posDesc + "'s column.");
        }
        if (hasNeg)
        {
            string boardKey = kindA == 2 ? keyB : keyA;
            if (boardKey == negKey && negOK)
            {
                return Msg(3, "Battery - is already connected.", "Let go of this wire. Next, connect battery + to " + posDesc + ".");
            }
            return Msg(3, "This jumper on battery - is in the wrong place.",
                "Unplug its breadboard end and move it to " + negDesc + "'s column.");
        }

        if (battPos == battNeg)
            return Msg(3, "Separate the two battery connections.", "Wire battery + to " + posDesc + " and battery - to " + negDesc + ".");

        return Msg(3, "Unplug this jumper and move it.",
            "Connect " + missingTerminal + " to " + missingDesc + " instead.");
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
            return Msg(4, "Wiring looks good. Switch the battery on.",
                "Flip the battery switch once. The LED should glow safely.");
        }

        if (c.Led.currentState == LEDComponent.LEDState.Glowing)
        {
            GuidedInstruction done = Msg(4, "The LED is glowing safely.", "Experiment complete.");
            done.Completed = true;
            return done;
        }

        float resistance = Mathf.Max(c.Resistor.resistance, 0.001f);
        float supply = c.Battery.batteryVoltage;
        float forward = Mathf.Max(0f, c.Led.forwardVoltage);
        float estimatedCurrent = Mathf.Max(0f, (supply - forward) / (resistance + Mathf.Max(c.Led.onResistance, 0.001f) + 0.5f));

        if (supply > forward && estimatedCurrent < c.Led.minGlowCurrent)
        {
            return Msg(4, "Use a lower-value resistor.",
                "Your " + FormatOhms(c.Resistor.nominalResistance) + " resistor limits the current too much for the LED to glow. Replace it with 330 Ω.");
        }

        return Msg(4, "Check the circuit connections.",
            "The battery is on, but the LED is not glowing. Make sure every component leg and jumper plug is snapped in. If the battery switch is off, flip it on.");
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
