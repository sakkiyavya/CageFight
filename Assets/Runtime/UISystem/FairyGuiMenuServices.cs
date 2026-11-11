using UnityEngine;

/// <summary>Owns UI-independent menu services outside all legacy Canvas hierarchies.</summary>
public sealed class FairyGuiMenuServices : MonoBehaviour
{
    public static FairyGuiMenuServices Instance { get; private set; }
    public FairyGuiMenuData Data { get; private set; }
    public PlayerLoadoutManager Loadout { get; private set; }
    public StageConfigLoader Stages { get; private set; }
    public GuideDialoguePlayer Guide { get; private set; }
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics(){Instance=null;}
    public static FairyGuiMenuServices Ensure()
    {
        if(Instance!=null)return Instance;
        var host=new GameObject(nameof(FairyGuiMenuServices));
        DontDestroyOnLoad(host);
        Instance=host.AddComponent<FairyGuiMenuServices>();
        Instance.Data=Resources.Load<FairyGuiMenuData>("FairyGUI/MenuData");
        var stages=new GameObject("StageData");stages.SetActive(false);
        stages.transform.SetParent(host.transform,false);
        Instance.Stages=stages.AddComponent<StageConfigLoader>();
        Instance.Stages.ConfigureDataOnly();
        stages.SetActive(true);
        Instance.Guide=host.AddComponent<GuideDialoguePlayer>();
        if(Instance.Data!=null)Instance.Guide.ConfigureTimings(Instance.Data);
        return Instance;
    }
    void Update()
    {
        if(Loadout==null && UserGlobalInfo.Instance!=null)
        {
            Loadout=UserGlobalInfo.Instance.GetComponent<PlayerLoadoutManager>();
            if(Loadout==null)Loadout=UserGlobalInfo.Instance.gameObject.AddComponent<PlayerLoadoutManager>();
        }
    }
    void OnDestroy(){if(Instance==this)Instance=null;}
}
