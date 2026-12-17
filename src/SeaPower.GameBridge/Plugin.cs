using AnchorChain;
using UnityEngine;

namespace SpCli.GameBridge;

[ACPlugin("crimean-tom.game-bridge", "SP-CLI", "0.2.10")]
public class Plugin : IAnchorChainMod
{
    public void TriggerEntryPoint()
    {
        GameObject host = new("Sea Power Game Bridge");
        UnityEngine.Object.DontDestroyOnLoad(host);
        host.AddComponent<GameBridge>();
    }
}
