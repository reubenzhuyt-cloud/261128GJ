namespace ExpeditionAnew.Core
{
    /// <summary>
    /// 容量默认值的唯一真源。JSON 的 `daily.bagCapacity` / `daily.warehouseCapacity`
    /// 覆盖它；JSON 缺省或 UI 需要兜底时都取这里，避免两处写不同的数字。
    ///
    /// 数值口径（用户设定）：背包 50 格、仓库 1000 格。
    /// </summary>
    public static class StorageCapacityDefaults
    {
        public const int Bag = 50;
        public const int Warehouse = 1000;
    }
}
