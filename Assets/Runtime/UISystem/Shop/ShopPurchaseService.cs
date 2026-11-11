/// <summary>供商店界面调用的购买入口；实际持久化由 UserGlobalInfoPersistence 处理。</summary>
public static class ShopPurchaseService
{
    public static bool TryPurchase(string productId)
    {
        UserGlobalInfo info = UserGlobalInfo.Instance;
        if (info == null || !ShopProductCatalog.TryGetProduct(productId, out ShopProductDefinition product))
            return false;

        UserGlobalInfoPersistence persistence = info.GetComponent<UserGlobalInfoPersistence>();
        if (persistence != null && !persistence.IsLoaded) return false;
        return info.TryPurchaseProduct(product);
    }
}
