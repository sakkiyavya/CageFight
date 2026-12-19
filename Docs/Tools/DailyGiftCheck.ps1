# Run with pwsh 7.2+. Compile the live catalog and gift transaction code in memory.
# Only the clock, Unity services, unrelated inventory types and save transport are fakes.
$ErrorActionPreference = 'Stop'
$runtime = Join-Path $PSScriptRoot '../../Assets/Runtime'
$catalog = Get-Content -LiteralPath "$runtime/UISystem/Shop/ShopGiftPackCatalog.cs" -Raw
$profile = Get-Content -LiteralPath "$runtime/UserGlobalInfo/UserGlobalInfo.cs" -Raw
$data = Get-Content -LiteralPath "$runtime/UserGlobalInfo/UserGlobalInfoData.cs" -Raw

function Get-GiftSourceSection([string]$source, [string]$start, [string]$end) {
    $first = $source.IndexOf($start, [StringComparison]::Ordinal)
    $last = $source.IndexOf($end, [StringComparison]::Ordinal)
    if ($first -lt 0 -or $last -le $first) { throw "Missing gift source section $start" }
    $source.Substring($first, $last - $first)
}

$saveFields = Get-GiftSourceSection $data 'public List<string> claimedGiftPackIds' 'public int lastLoginRewardDay'
$oneTime = Get-GiftSourceSection $profile 'internal bool HasClaimedGiftPack' 'internal enum DailyReward'
$methods = Get-GiftSourceSection $profile 'internal int DailyGiftCount' 'private List<string> OwnedIds'
$runner = @"
using System.Text.Json;
using Mathf = System.Math;
using Offer = ShopGiftPackCatalog.Offer;
using Payment = ShopGiftPackCatalog.Payment;
$catalog

namespace UnityEngine {
    public class ScriptableObject { public static implicit operator bool(ScriptableObject o) => o != null; }
    public class Sprite : ScriptableObject {}
    public class Resources { public static T Load<T>(string path) => default; }
    class SerializeField : Attribute {}
    class HideInInspector : Attribute {}
    class Min : Attribute { public Min(int n) {} }
    class TextArea : Attribute { public TextArea(int a, int b) {} }
    class InspectorName : Attribute { public InspectorName(string text) {} }
}
namespace UnityEngine.Serialization { class FormerlySerializedAs : Attribute { public FormerlySerializedAs(string name) {} } }
public enum ShopProductKind { Troop, Engineer, Spell }
public class ShopProductDefinition {
    public ShopProductKind kind;
    public string contentId, productId, recruitName;
    public int catStar, recruitDiamondPrice;
}
public class TroopDefinition : ScriptableObject {
    public string Id, PrefabKey, DisplayName;
    public bool HeroOnly, StageEnemyOnly, HeroRule;
}
public class EngineerDefinition { public string Name; }
class FairyGuiEngineerRoster { public static EngineerDefinition Presentation(EngineerDefinition e) => e; }
class ResourceManager {
    public static ResourceManager Instance => null;
    public string DisplayName;
    public bool TryGetEngineer(string key, out EngineerDefinition e) => throw new NotSupportedException();
    public bool TryGetSpell(string key, out ResourceManager s) => throw new NotSupportedException();
}
class EngineerWeaponEquipment {
    public static string[] Names => Array.Empty<string>();
    public static bool IsUniversal(int id) => false;
}
class ShopProductCatalog {
    public static bool TryGetProduct(string id, out ShopProductDefinition p) => throw new NotSupportedException();
}
class StageProgression {
    public const int CatChapter = 2;
    public static bool IsPlayableStage(int id) => false;
    public static bool IsLocalTestStage(int id) => false;
    public static bool IsCatCampaignOpen(UserGlobalInfo info) => false;
    public static bool IsNormalUnlocked(UserGlobalInfo info, int id) => false;
}
class RewardedAdSettings {
    public static RewardedAdSettings Current => null;
    public string homeGoldAdUnitId;
    public static string Resolve(string id, string fallback) => "fixture";
}
class DailyRecruitment {
    public static int Today = 20261218;
    public static void ReconcileOffers(UserGlobalInfo p, object o, string id) => throw new NotSupportedException();
    public static bool Eligible(UserGlobalInfo p, ShopProductDefinition d) => false;
}
public class UserGlobalInfoData {
    $saveFields
    public int goldBarCount, diamondCount, brassKeyCount, crystalKeyCount;
    public long mineGoldPending, mineDiamondPending, mineLastCollectUtc;
    public object dailyRecruitment;
    public List<int> ownedEngineerWeaponIndices;
}
class UserGlobalInfoPersistence {
    public Action SaveNow;
}
public class UserGlobalInfo : ScriptableObject {
    public UserGlobalInfoData Data = new UserGlobalInfoData();
    public int GoldBarCount => Data.goldBarCount;
    public int DiamondCount => Data.diamondCount;
    public int BrassKeyCount => Data.brassKeyCount;
    public int CrystalKeyCount => Data.crystalKeyCount;
    public int RewardedVideoCompletedCount;
    public Action Changed;
    public bool CatRaceUnlocked => false;
    public bool IsTroopOwned(string id) => false;
    public bool OwnsGiftWeapon(int id) => false;
    public bool IsProductOwned(ShopProductKind k, string id) => false;
    public bool IsStageCleared(int id, bool master) => false;
    List<string> EnsureOwnedIds(ShopProductKind k) => throw new NotSupportedException();
    (long GoldPending, long DiamondPending) GetMineStatus(long time) => throw new NotSupportedException();
    readonly UserGlobalInfoPersistence storage = new UserGlobalInfoPersistence();
    T GetComponent<T>() where T:class => storage as T;
    $oneTime
    $methods

    public static void Run() {
        var json = new JsonSerializerOptions { IncludeFields = true };
        string saved = null;
        var player = new UserGlobalInfo();
        player.storage.SaveNow = () => saved = JsonSerializer.Serialize(player.Data, json);
        void Restart() => player.Data = JsonSerializer.Deserialize<UserGlobalInfoData>(saved, json);
        void Check(bool ok, string name) {
            if (!ok) throw new Exception(name);
            Console.WriteLine("PASS " + name);
        }

        Offer Key(string id, bool brass) => new Offer {
            payment = (Payment)4, rowId = "video", dailyClaimId = id, dailyClaimLimit = 3,
            videosPerClaim = 3, goldBars = 0, brassKeys = brass ? 1 : 0, crystalKeys = brass ? 0 : 1
        };
        var b = Key("brass", true);
        var c = Key("crystal", false);
        bool Buy(Offer offer, int completed = 1) => player.TryPurchaseGiftPack(offer, completed, null);
        int Count(Offer offer) => player.DailyGiftCount(offer, DailyRecruitment.Today);
        Check(b.IsDailyVideo && b.VideosNeeded == 1 && b.CanPurchase, "legacy daily offer needs one video");
        Check(!Buy(b, 0) && !Buy(b, 3) && saved == null && Count(b) == 0, "invalid completions do not spend quota");
        Check(Buy(b) && Buy(b) && Count(b) == 2 && Count(c) == 0, "two independent daily counters");
        Restart();
        Check(Count(b) == 2 && Buy(b) && !Buy(b) && player.BrassKeyCount == 3, "resume at two and reject fourth");
        Check(Buy(c) && Buy(c) && Buy(c) && !Buy(c) && player.CrystalKeyCount == 3, "crystal gift daily limit");
        Restart();
        Check(player.GiftPurchaseIssue(b) != null && player.GiftPurchaseIssue(c) != null, "saved limits block ads before playback");
        DailyRecruitment.Today++;
        Check(Count(b) == 0 && player.GiftPurchaseIssue(b) == null, "new day before playback");
        DailyRecruitment.Today++;
        Check(Buy(b) && Count(b) == 1 && Count(c) == 0 && player.BrassKeyCount == 4, "midnight uses completion day");
        Restart();
        DailyRecruitment.Today--;
        Check(!Buy(c), "clock rollback cannot reopen the previous day");
        DailyRecruitment.Today++;
        var milestone = new Offer {
            rowId = "special", payment = Payment.Video, oneTimeClaimId = "once",
            unlockCondition = ShopGiftPackCatalog.UnlockCondition.RewardedVideos, requiredVideoCount = 40
        };
        Check(!Buy(milestone), "milestone prerequisite preserved");
        player.RewardedVideoCompletedCount = 40;
        Check(!Buy(milestone, 0) && Buy(milestone), "milestone reward needs its own single ad");
        Restart();
        Check(!Buy(milestone) && Count(b) == 1, "one-time claim survives restart without spending key quota");
        var free = new Offer {
            rowId = "special", payment = Payment.Free, oneTimeClaimId = "bonus",
            unlockCondition = ShopGiftPackCatalog.UnlockCondition.RewardedVideos, requiredVideoCount = 5
        };
        Check(Buy(free, 0) && !Buy(free, 0), "unlocked free milestone still grants once without playback");
        var gold = new Offer { rowId = "video", payment = Payment.Video, goldBars = 100 };
        var gems = new Offer { rowId = "video", payment = Payment.Video, goldBars = 0, diamonds = 5 };
        int before = player.GoldBarCount;
        Check(Buy(gold) && Buy(gems) && player.GoldBarCount == before + 100 && player.DiamondCount == 5
            && Count(b) == 1 && Count(c) == 0, "ordinary currency videos remain independent of key limits");
    }
}
"@
Add-Type -TypeDefinition $runner -CompilerOptions '/nowarn:0649'
[UserGlobalInfo]::Run()
