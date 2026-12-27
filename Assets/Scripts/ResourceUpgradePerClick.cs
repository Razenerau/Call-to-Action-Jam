using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

// A specific type of upgrade that inherits from ResourceUpgrade.
// Allows creating assets directly from Unity menu: Create -> Resource Upgrade -> Resource Per Click
[CreateAssetMenu(menuName = "Resource Upgrade/Resource Per Click", fileName = "Resource Per Click")]
public class ResourceUpgradePerClick : ResourceUpgrade
{
    // Implementation of abstract method: Adds value to manual click strength
    public override void ApplyUpgrade() => ApplyUpgrade(1);

    // Bought `times` times at once. (The upgrade sound is played by GameManager, once per purchase.)
    public override void ApplyUpgrade(int times)
    {
        // Levels past a prestige (level 100...) add much more: see Prestige Every.
        GameManager.instance.ResourcePerClickUpgrade += AmountFor(times);
        Level += times;

        if(isLast)
        {
            SceneManager.LoadScene("End");
        }
    }
}