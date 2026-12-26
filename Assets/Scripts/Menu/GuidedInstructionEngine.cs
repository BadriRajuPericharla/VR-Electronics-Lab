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
        "Buy the 4 parts from the shop",
        "Place the 5v battery on the breadboard",
        "Place the LED and the 330 \u03a9 resistor",
        "Connect the 2 jumper wires",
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
            return Msg(1, "Hold the 5v battery over a free flat strip on the breadboard until the preview turns green, then release the trigger.",
                "Keep holding the trigger. The flat strip is the blank channel between the breadboard's hole rows. Green preview = valid spot; red preview = blocked by holes or another part. Release the trigger over a green spot to stand the battery upright (it switches on automatically).");
        }
        if (!c.BatteryPlaced)
        {
            string batteryText = FormatVolts(c.Battery.batteryVoltage) + " battery";
            return Msg(1, "Pick up the " + batteryText + " in front of you and place it on a free flat strip of the breadboard.",
                "Grab the battery by its body with the trigger. Hold it over the blank channel between the hole rows until the hologram preview turns green, then release the trigger. It seats upright on the board and switches on automatically.");
        }

        bool ledPlaced = IsSnapped(c.Led);
        bool resistorPlaced = IsSnapped(c.Resistor);
        if (!ledPlaced || !resistorPlaced)
        {
            bool ledHeld = IsHeld(c.Led.gameObject);
            bool resistorHeld = IsHeld(c.Resistor.gameObject);

            if (!ledPlaced)
            {
                if (resistorPlaced)
                {
                    string instr = ledHeld
                        ? "Place the LED so one leg shares a strip with one resistor leg and the other leg goes into a different free strip."
                        : "Pick up the LED and place it on the breadboard beside the 330 \u03a9 resistor.";
                    return Msg(2, instr,
                        "The LED has two legs: the longer leg is the anode (+), the shorter leg is the cathode (-). A strip is one connected line of 5 holes running across the main area. Snap one LED leg into the resistor's strip and the other LED leg into a different free strip, then release the trigger.");
                }

                string ledInstr = ledHeld
                    ? "Place the LED: put its two legs into two different free strips on the breadboard."
                    : "The battery is in place. Pick up the LED in front of you and place it on the breadboard.";
                return Msg(2, ledInstr,
                    "The LED has two legs: the longer leg is the anode (+), the shorter leg is the cathode (-). A strip is one connected line of 5 holes running across the main area. Put the two legs into two DIFFERENT free strips, then release the trigger.");
            }

            string resistorInstr = resistorHeld
                ? "Place the resistor: one leg shares a strip with one LED leg, the other goes into a different free strip."
                : "Pick up the 330 \u03a9 resistor in front of you and place it on the breadboard next to the LED.";
            return Msg(2, resistorInstr,
                "A strip is one connected line of 5 holes running across the main area. Snap one resistor leg into the same strip as one LED leg, and the other resistor leg into a DIFFERENT free strip, then release the trigger.");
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
                ? "You are holding it now: move it over the red delete bin and release the trigger to scrap it."
                : "Pick the " + volts + " battery up with the trigger, move it over the red delete bin and release the trigger to scrap it.";
            return Msg(0,
                "Wrong part: the " + volts + " battery is too strong and would destroy the LED. Scrap it in the red delete bin.",
                how + " Then press B on your right controller (or Space on the keyboard) to open the shop and buy the 5v battery.");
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
                ? "You are holding it now: move it over the red delete bin and release the trigger to scrap it."
                : "Pick the " + ohms + " resistor up with the trigger, move it over the red delete bin and release the trigger to scrap it.";
            return Msg(0,
                "Wrong part: the " + ohms + " resistor is not right for this circuit. Scrap it in the red delete bin and buy a 330 \u03a9 resistor.",
                why + " " + how + " Then press B (or Space) to open the shop and buy the 330 \u03a9 resistor.");
        }

        // Components that do not belong in Experiment 01 at all.
        foreach (CapacitorComponent capacitor in c.Capacitors)
        {
            if (capacitor == null) continue;

            string how = IsHeld(capacitor.gameObject)
                ? "You are holding it now: move it over the red delete bin and release the trigger to scrap it."
                : "Pick the capacitor up with the trigger, move it over the red delete bin and release the trigger to scrap it.";
            return Msg(0,
                "Wrong part: a capacitor is not used in this experiment. Scrap it in the red delete bin.",
                how + " This circuit needs only a 5v battery, a 330 \u03a9 resistor, an LED and 2 jumper wires. Then continue with the step shown on this panel.");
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
            instruction = "Buy a 5v battery. Press B (right controller) or Space to open the shop.";
            detail = "The shop is fixed on your right. Click Power \u2192 Battery \u2192 5v \u2192 Spawn; the next button is highlighted in amber. The 5v battery powers the circuit.";
        }
        else if (c.NeedsResistor)
        {
            if (c.AnyBurnedResistor)
            {
                instruction = "The 330 \u03a9 resistor is burned out. Open the shop with B or Space.";
                detail = "Click Passive \u2192 Resistor \u2192 330\u03a9 \u2192 Spawn. Then pull the burned resistor off the breadboard: hold the trigger on it for 1.5 seconds.";
            }
            else
            {
                instruction = "Battery placed. Now buy a 330 \u03a9 resistor: press B or Space.";
                detail = "Click Passive \u2192 Resistor \u2192 330\u03a9 \u2192 Spawn (amber highlight = next click). The 330 \u03a9 resistor limits the current so the LED stays safe.";
            }
        }
        else if (c.NeedsLed)
        {
            if (c.AnyBlownLed)
            {
                instruction = "The LED is burned out. Open the shop with B or Space for a new LED.";
                detail = "Click Active \u2192 LED \u2192 any value \u2192 Spawn. Then pull the burned LED off the breadboard: hold the trigger on it for 1.5 seconds.";
            }
            else
            {
                instruction = "Next, buy an LED: press B (right controller) or Space to open the shop.";
                detail = "Click Active \u2192 LED \u2192 any value \u2192 Spawn. Every LED colour is safe with the 330 \u03a9 resistor; the amber highlight shows each click.";
            }
        }
        else
        {
            int missingWires = 2 - c.Wires.Length;
            if (missingWires == 1)
            {
                instruction = "Buy 1 more jumper wire: press B or Space to open the shop.";
                detail = "You have 1 of 2 jumper wires. Click Wires \u2192 Jumper Wire \u2192 Spawn. The shop closes after each Spawn.";
            }
            else
            {
                instruction = "Buy 2 jumper wires: press B (right controller) or Space to open the shop.";
                detail = "Click Wires \u2192 Jumper Wire \u2192 Spawn. The shop closes after each Spawn, so press B or Space again for the second wire.";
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
            return Msg(2, "Place the LED and the 330 \u03a9 resistor on the breadboard.",
                "Each part has 2 legs. Push both legs of each part into free holes in the main area of the breadboard.");

        if (c.Solver != null) c.Solver.Solve();

        Node ledA = led.legs[0].node;
        Node ledC = led.legs[1].node;
        Node r0 = resistor.legs[0].node;
        Node r1 = resistor.legs[1].node;
        Node battPos = battery.legs != null && battery.legs.Length > 0 ? battery.legs[0].node : null;
        Node battNeg = battery.legs != null && battery.legs.Length > 1 ? battery.legs[1].node : null;

        if (ledA == null || ledC == null || r0 == null || r1 == null || battPos == null || battNeg == null)
            return Msg(2, "Seat the LED, the 330 \u03a9 resistor and the battery firmly.",
                "Push every component leg and jumper plug into a hole until it snaps into place. Keep holding the part until it snaps.");

        if (ledA == ledC)
            return Msg(3, "Move one LED leg to a different strip.",
                "Both LED legs are in the same connected strip (a strip is one line of 5 holes), so they are short-circuited. Lift the LED out (hold trigger 1.5 s) and plug its legs into two DIFFERENT strips.");

        if (r0 == r1)
            return Msg(3, "Move one resistor leg to a different strip.",
                "Both resistor legs are in the same connected strip (a strip is one line of 5 holes), so they are short-circuited. Lift the resistor out (hold trigger 1.5 s) and plug its legs into two DIFFERENT strips.");

        bool sharesCathode = ledC == r0 || ledC == r1;
        bool sharesAnode = ledA == r0 || ledA == r1;

        if (!sharesCathode && !sharesAnode)
        {
            return Msg(3, "Make the LED and the 330 \u03a9 resistor share one strip.",
                "The resistor must touch one LED leg. Lift the resistor out (hold trigger 1.5 s), put one leg into the same strip as one LED leg, and its other leg into a different free strip.");
        }
        if (sharesCathode && sharesAnode)
        {
            return Msg(3, "Move one resistor leg to a free strip.",
                "The resistor sits across the same two strips as the LED, side by side. Lift the resistor out (hold trigger 1.5 s), then plug one leg into the same strip as one LED leg and the other into a free strip.");
        }

        Node posTarget, negTarget;
        string posDesc, negDesc, posKey, negKey, sharedKey;
        if (sharesCathode)
        {
            posTarget = ledA;
            negTarget = ledC == r0 ? r1 : r0;
            posDesc = "the LED's anode (longer leg)";
            negDesc = "the resistor's outer leg";
            posKey = GetKey(led.legs[0], c.Breadboard);
            negKey = GetKey(ledC == r0 ? resistor.legs[1] : resistor.legs[0], c.Breadboard);
            sharedKey = GetKey(led.legs[1], c.Breadboard);
        }
        else
        {
            posTarget = ledA == r0 ? r1 : r0;
            negTarget = ledC;
            posDesc = "the resistor's outer leg";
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
            return Msg(3, "Separate the two battery wires.",
                "Battery + and battery - must not touch the same strip. Wire battery + to " + posDesc + " and battery - to " + negDesc + ".");
        }

        if (!posOK)
        {
            if (battPos == negTarget)
            {
                if (battNeg == posTarget)
                {
                    return Msg(3, "Both jumpers are on the wrong ends.",
                        "Swap the two breadboard ends: battery + goes to " + posDesc + ", and battery - goes to " + negDesc + ".");
                }
                return Msg(3, "The battery + jumper is on the wrong end.",
                    "Hold the placed plug for 1.5 seconds to unplug it, then plug it into the same strip as " + posDesc + ".");
            }
            if (battPos == ledA || battPos == ledC)
            {
                // Only report the junction when it is genuinely the shared middle node.
                if (battPos == ledA && sharesCathode && battPos != posTarget)
                {
                    return Msg(3, "Battery + is on the junction between resistor and LED.",
                        "Unplug that jumper end (hold trigger 1.5 s) and move it to the same strip as " + posDesc + ".");
                }
                if (battPos == ledC && sharesAnode && battPos != posTarget)
                {
                    return Msg(3, "Battery + is on the junction between resistor and LED.",
                        "Unplug that jumper end (hold trigger 1.5 s) and move it to the same strip as " + posDesc + ".");
                }
            }
            if (HasTerminalOnAnyWire(wires, true))
            {
                return Msg(3, "The battery + jumper is in the wrong strip.",
                    "Hold the placed plug for 1.5 seconds to unplug it, then move it into the same strip as " + posDesc + ".");
            }
            return Msg(3, "Connect battery + to " + posDesc + " with a jumper wire.",
                "Pick up a jumper wire in front of you. Snap one plug onto the battery + terminal and the other into a free hole in the same strip as " + posDesc + ".");
        }

        if (battNeg == posTarget)
        {
            return Msg(3, "The battery - jumper is on the wrong end.",
                "Hold the placed plug for 1.5 seconds to unplug it, then plug it into the same strip as " + negDesc + ".");
        }
        if ((battNeg == ledA && sharesCathode && battNeg != negTarget) || (battNeg == ledC && sharesAnode && battNeg != negTarget))
        {
            return Msg(3, "Battery - is on the junction between resistor and LED.",
                "Unplug that jumper end (hold trigger 1.5 s) and move it to the same strip as " + negDesc + ".");
        }
        if (HasTerminalOnAnyWire(wires, false))
        {
            return Msg(3, "The battery - jumper is in the wrong strip.",
                "Hold the placed plug for 1.5 seconds to unplug it, then move it into the same strip as " + negDesc + ".");
        }
        return Msg(3, "Connect battery - to " + negDesc + " with the second jumper wire.",
            "Pick up the other jumper wire in front of you. Snap one plug onto the battery - terminal and the other into a free hole in the same strip as " + negDesc + ".");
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
                    "Keep holding the wire: one plug is in the right strip. Snap the free plug onto the battery " + (positiveTerminal ? "+" : "-") + " terminal.");
            }
            if (kind == 4 && key == targetKey)
            {
                return Msg(3, "Finish the jumper in the right strip.",
                    "Keep holding the wire: one plug is on battery " + (positiveTerminal ? "+" : "-") + ". Snap the free plug into a free hole in the same strip as " + targetDesc + ".");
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
            return Msg(3, "Hold the jumper wire and plug one end onto " + missingTerminal + ".",
                "Snap one plug onto the " + missingTerminal + " terminal, then snap the other plug into a free hole in the same strip as " + missingDesc + ".");
        }

        if (aSnapped != bSnapped)
        {
            int kind = aSnapped ? kindA : kindB;
            string key = aSnapped ? keyA : keyB;

            if (kind == 1) // battery + terminal
            {
                return Msg(3, "Plug the free end into the same strip as " + posDesc + ".",
                    "One plug is already on battery +. Snap the free plug into a free hole in the same strip as " + posDesc + ".");
            }
            if (kind == 2) // battery - terminal
            {
                return Msg(3, "Plug the free end into the same strip as " + negDesc + ".",
                    "One plug is already on battery -. Snap the free plug into a free hole in the same strip as " + negDesc + ".");
            }
            if (kind == 3)
            {
                return Msg(3, "Move this end off the other battery terminal.",
                    "A jumper only connects the battery terminal to the breadboard. Snap the free plug into a free hole in the same strip as " + missingDesc + ".");
            }
            if (kind == 4)
            {
                if (key == posKey)
                {
                    if (!posOK)
                        return Msg(3, "Plug the free end onto battery +.", "One plug is already in the right strip.");
                    return Msg(3, "Battery + is already connected.", "Let go of this wire. Next, connect battery - to " + negDesc + " with the other jumper wire.");
                }
                if (key == negKey)
                {
                    if (!negOK)
                        return Msg(3, "Plug the free end onto battery -.", "One plug is already in the right strip.");
                    return Msg(3, "Battery - is already connected.", "Let go of this wire. Next, connect battery + to " + posDesc + " with the other jumper wire.");
                }
                if (key == sharedKey)
                {
                    return Msg(3, "That strip is the junction between the LED and resistor.",
                        "Let go of the wire. Hold the placed plug for 1.5 seconds to unplug it, then move it to the same strip as " + posDesc + ".");
                }
                return Msg(3, "Move this jumper's breadboard end to the right strip.",
                    "Let go of the wire. Hold the placed plug for 1.5 seconds until it releases, then plug it into a free hole in the same strip as " + missingDesc + ".");
            }
        }

        // Both ends are seated while the player holds the wire: it is currently
        // doing something, possibly the right thing. Give feedback tied to it.
        bool hasPos = kindA == 1 || kindB == 1;
        bool hasNeg = kindA == 2 || kindB == 2;

        if (hasPos && hasNeg)
        {
            return Msg(3, "Move one end off the battery.",
                "A jumper connects ONE battery terminal to the breadboard. Connecting battery + straight to battery - is a short circuit.");
        }
        if (hasPos)
        {
            string boardKey = kindA == 1 ? keyB : keyA;
            if (boardKey == posKey && posOK)
            {
                return Msg(3, "Battery + is already connected.", "Let go of this wire. Next, connect battery - to " + negDesc + " with the other jumper wire.");
            }
            return Msg(3, "This jumper on battery + is in the wrong strip.",
                "Hold the placed plug for 1.5 seconds to unplug it, then move it into the same strip as " + posDesc + ".");
        }
        if (hasNeg)
        {
            string boardKey = kindA == 2 ? keyB : keyA;
            if (boardKey == negKey && negOK)
            {
                return Msg(3, "Battery - is already connected.", "Let go of this wire. Next, connect battery + to " + posDesc + " with the other jumper wire.");
            }
            return Msg(3, "This jumper on battery - is in the wrong strip.",
                "Hold the placed plug for 1.5 seconds to unplug it, then move it into the same strip as " + negDesc + ".");
        }

        if (battPos == battNeg)
            return Msg(3, "Separate the two battery wires.", "Wire battery + to " + posDesc + " and battery - to " + negDesc + ".");

        return Msg(3, "Move this jumper to the right terminal.",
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
            return Msg(4, "Switch the battery on: lift it off the breadboard and set it back down.",
                "The battery powers on automatically when placed. Grab it with the trigger, lift it off the board, then release it on a free flat strip.");
        }

        if (c.Led.currentState == LEDComponent.LEDState.Glowing)
        {
            GuidedInstruction done = Msg(4, "The LED is glowing safely. Experiment complete!", "You built the circuit with a 5v battery, a 330 \u03a9 resistor, an LED and 2 jumper wires.");
            done.Completed = true;
            return done;
        }

        float resistance = Mathf.Max(c.Resistor.resistance, 0.001f);
        float supply = c.Battery.batteryVoltage;
        float forward = Mathf.Max(0f, c.Led.forwardVoltage);
        float estimatedCurrent = Mathf.Max(0f, (supply - forward) / (resistance + Mathf.Max(c.Led.onResistance, 0.001f) + 0.5f));

        if (supply > forward && estimatedCurrent < c.Led.minGlowCurrent)
        {
            return Msg(4, "Replace the resistor with a 330 \u03a9 resistor.",
                "Your " + FormatOhms(c.Resistor.nominalResistance) + " resistor limits the current too much for the LED to glow. Lift it out (hold trigger 1.5 s), bin it, and buy a 330 \u03a9 resistor in the shop.");
        }

        return Msg(4, "Check the circuit connections.",
            "The battery is on, but the LED is not glowing. Make sure every part leg and jumper plug is snapped into a hole, the LED's longer leg faces the resistor, and the two jumpers link battery + and battery - to the outside legs.");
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
