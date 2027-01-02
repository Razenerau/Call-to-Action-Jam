using BreakInfinity;
using System.Collections;
using System.Collections.Generic;
using System.Resources;
using UnityEngine;

// A specific type of upgrade that adds passive income per second over time.
// Allows creating assets directly from Unity menu: Create -> Resource Upgrade -> Resource Per Second
[CreateAssetMenu(menuName = "Resource Upgrade/Resource Per Second", fileName = "Resource Per Second")]
public class ResourceUpgradePerSecondPerClick : ResourceUpgrade
{
    public override string PerWhat => "s";

    // Implementation of abstract method: Spawns a timer object and updates total passive income
    public override void ApplyUpgrade() => ApplyUpgrade(1);

    // Bought `times` times at once: one timer for all of them, not one each.
    public override void ApplyUpgrade(int times) {
        // Levels past a prestige (level 100...) add much more: see Prestige Every.
        BigDouble amount = AmountFor(times);
        Level += times;

        // Spawns (instantiates) a timer prefab at position (0,0,0), under "Runtime (made by scripts) > Passive Income Timers"
        GameObject go = Instantiate(GameManager.instance.ResourcePerSecondObjectToSpawn, Vector3.zero, Quaternion.identity, RuntimeObjects.Group("Passive Income Timers"));
        
        // Configures the spawned timer object with this upgrade's resource amount
        go.GetComponent<ResourcePerSecondTimer>().ResourcePerSecond = amount;
        
        // Updates GameManager's passive resource tracking and UI display
        GameManager.instance.SimpleResourcePerSecondIncrease(amount);
    }
}