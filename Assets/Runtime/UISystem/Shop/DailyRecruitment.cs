using System;
using System.Collections.Generic;
using System.Linq;

[Serializable]
public sealed class DailyRecruitmentState
{
    public int day;
    public int refreshes;
    public List<string> offers = new List<string>();
    public List<string> seen = new List<string>();
}

internal static class DailyRecruitment
{
    internal const int Slots = 4;
    internal const int DailyLimit = 3;
    internal static int Today
    {
        get
        {
            DateTime china = DateTime.UtcNow.AddHours(8);
            return china.Year * 10000 + china.Month * 100 + china.Day;
        }
    }

    internal static bool Ready(UserGlobalInfo user)
    {
        if (!user) return false;
        var persistence = user.GetComponent<UserGlobalInfoPersistence>();
        return !persistence || persistence.IsLoaded;
    }

    internal static bool Eligible(UserGlobalInfo user, ShopProductDefinition product) =>
        product != null && product.kind == ShopProductKind.Troop && product.currency == ShopCurrency.Diamond && product.recruitDiamondPrice > 0
        && ShopGiftPackCatalog.GiftSource(product.kind, product.contentId) == null
        && (product.catStar == 0 || user.CatRaceUnlocked)
        && !string.IsNullOrWhiteSpace(product.recruitName) && !user.IsTroopOwned(product.contentId)
        && (product.recruitAfterStage <= 0 || user.IsStageCleared(product.recruitAfterStage, false)
            || user.IsStageCleared(product.recruitAfterStage, true));

    private static IEnumerable<ShopProductDefinition> Pool(UserGlobalInfo user) =>
        ShopProductCatalog.GetProducts(ShopProductKind.Troop).Where(p => Eligible(user, p)).GroupBy(p => p.contentId).Select(g => g.First());

    // Reconcile an existing day's shelves without consuming a refresh or resetting the day's quota.
    internal static void ReconcileOffers(UserGlobalInfo user, DailyRecruitmentState saved, string grantedTroop = null)
    {
        if (saved?.offers == null || saved.seen == null || saved.day < Today) return;
        // 保留本日已购买的卡位，只有下架、赠送和未解锁阵营的卡位需要补货。
        saved.offers.RemoveAll(id => !ShopProductCatalog.TryGetProduct(id, out var p) ||
            ShopGiftPackCatalog.GiftSource(p.kind, p.contentId) != null ||
            p.contentId == grantedTroop || user.CatStarterTroopIds?.Contains(p.contentId) == true ||
            (!user.CatRaceUnlocked && p.catStar > 0));
        if (saved.offers.Count >= Slots) return;
        var available = Pool(user).Select(p => p.productId).Except(saved.offers).ToList();
        while (saved.offers.Count < Slots && available.Count > 0)
        {
            int index = UnityEngine.Random.Range(0, available.Count);
            string id = available[index];
            saved.offers.Add(id);
            if (!saved.seen.Contains(id)) saved.seen.Add(id);
            available.RemoveAt(index);
        }
    }

    internal static DailyRecruitmentState Get(UserGlobalInfo user)
    {
        if (!Ready(user)) return null;
        var saved = user.Recruitment;
        int day = Today;
        // A backwards clock change must not grant a fresh quota.
        if (saved != null && saved.day >= day && saved.offers != null && saved.seen != null)
            return saved;
        var next = Roll(user, null, day);
        user.CommitRecruitment(next);
        return next;
    }

    internal static bool CanRefresh(UserGlobalInfo user, DailyRecruitmentState current) =>
        current != null && current.day == Today && current.refreshes < DailyLimit
        && (DateTime.UtcNow.AddHours(8).TimeOfDay < TimeSpan.FromHours(24) - TimeSpan.FromMinutes(2))
        && Pool(user).Any(p => !current.offers.Contains(p.productId));

    internal static DailyRecruitmentState Prepare(UserGlobalInfo user, DailyRecruitmentState current) =>
        CanRefresh(user, current) ? Roll(user, current, current.day) : null;

    internal static bool Finish(UserGlobalInfo user, DailyRecruitmentState current, DailyRecruitmentState next)
    {
        if (next == null || !Ready(user) || UserGlobalInfo.Instance != user
            || user.Recruitment != current || current.day != Today) return false;
        if (!next.offers.Any(id => !current.offers.Contains(id)
            && ShopProductCatalog.TryGetProduct(id, out var p) && Eligible(user, p))) return false;
        // 播放刷新视频时可能恰好解锁猫族，预先抽取的商品也要排除刚赠送的兵种。
        ReconcileOffers(user, next);
        user.CommitRecruitment(next);
        return true;
    }

    internal static bool Buy(UserGlobalInfo user, DailyRecruitmentState batch, ShopProductDefinition quoted)
    {
        if (batch == null || quoted == null || !Ready(user) || UserGlobalInfo.Instance != user
            || batch != Get(user) || !batch.offers.Contains(quoted.productId)
            || !ShopProductCatalog.TryGetProduct(quoted.productId, out var current) || current != quoted
            || !Eligible(user, current)) return false;
        return user.CommitRecruitmentPurchase(current);
    }

    private static DailyRecruitmentState Roll(UserGlobalInfo user, DailyRecruitmentState previous, int day)
    {
        var ids = Pool(user).Select(p => p.productId).ToList();
        for (int i = ids.Count - 1; i > 0; --i)
        {
            int j = UnityEngine.Random.Range(0, i + 1);
            string item = ids[i]; ids[i] = ids[j]; ids[j] = item;
        }
        var offers = ids.OrderBy(id => previous == null || !previous.seen.Contains(id) ? 0
            : !previous.offers.Contains(id) ? 1 : 2).Take(Slots).ToList();
        return new DailyRecruitmentState
        {
            day = day, refreshes = previous == null ? 0 : previous.refreshes + 1,
            offers = offers, seen = (previous?.seen ?? new List<string>()).Union(offers).ToList()
        };
    }
}
