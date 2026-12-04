using UnityEngine;

namespace ExpeditionAnew.UI
{
    /// <summary>
    /// 掉落物自写抛射的全部纯计算：初速、重力积分、落地时间、自转角。
    /// 不碰 Rigidbody / Collider / PhysX，也不用 <see cref="UnityEngine.Random"/>，
    /// 随机只由 <c>seed</c> 决定，便于 EditMode 直接断言。
    /// </summary>
    public static class DropDownMath
    {
        /// <summary>
        /// 一次击杀最多铺几件掉落物。掉落池上限 48，留余量给连杀；
        /// 数据侧一条串再长也不会把池打爆（超出部分只记日志、不再铺）。
        /// </summary>
        public const int MaxDropsPerKill = 12;

        /// <summary>
        /// 把 <paramref name="seed"/> 与通道号混成 [0,1) 的确定性随机数。
        /// 同一 (seed, channel) 永远返回同一个值；不同通道互相独立。
        /// </summary>
        public static float NextUnit(int seed, int channel)
        {
            unchecked
            {
                uint x = (uint)(seed * 73856093) ^ (uint)(channel * 19349663);
                if (x == 0u) x = 0x9E3779B9u;
                x ^= x << 13;
                x ^= x >> 17;
                x ^= x << 5;
                x ^= x << 13;
                x ^= x >> 17;
                x ^= x << 5;
                return (x & 0xFFFFFFu) / 16777216f;
            }
        }

        /// <summary>
        /// 生成一次抛射的初速向量：仰角落在 [<paramref name="angleMin"/>, <paramref name="angleMax"/>]，
        /// 速率落在 [<paramref name="speedMin"/>, <paramref name="speedMax"/>]，水平方位随机铺开。
        /// </summary>
        public static Vector3 LaunchVelocity(float angleMin, float angleMax, float speedMin, float speedMax, int seed)
        {
            float angleLo = Mathf.Min(angleMin, angleMax);
            float angleHi = Mathf.Max(angleMin, angleMax);
            float speedLo = Mathf.Min(speedMin, speedMax);
            float speedHi = Mathf.Max(speedMin, speedMax);

            float angle = Mathf.Lerp(angleLo, angleHi, NextUnit(seed, 0)) * Mathf.Deg2Rad;
            float speed = Mathf.Lerp(speedLo, speedHi, NextUnit(seed, 1));
            float azimuth = NextUnit(seed, 2) * Mathf.PI * 2f;

            float horizontal = Mathf.Cos(angle) * speed;
            return new Vector3(
                Mathf.Cos(azimuth) * horizontal,
                Mathf.Sin(angle) * speed,
                Mathf.Sin(azimuth) * horizontal);
        }

        /// <summary>一步位移（解析解：<c>p + v·dt − ½g·dt²</c>），与 <see cref="StepVelocity"/> 配套。</summary>
        public static Vector3 StepPosition(Vector3 position, Vector3 velocity, float gravity, float dt)
        {
            if (dt <= 0f) return position;
            float g = Mathf.Max(0f, gravity);
            return position + velocity * dt + new Vector3(0f, -0.5f * g * dt * dt, 0f);
        }

        /// <summary>一步速度更新（<c>v − g·dt</c>）。</summary>
        public static Vector3 StepVelocity(Vector3 velocity, float gravity, float dt)
        {
            if (dt <= 0f) return velocity;
            return velocity + new Vector3(0f, -Mathf.Max(0f, gravity) * dt, 0f);
        }

        /// <summary>
        /// 从 <paramref name="startHeight"/> 抛到 <paramref name="groundHeight"/> 所需时间。
        /// 已在地面或以下返回 0；重力为 0 时永不落地，也返回 0（由调用方按落地处理）。
        /// </summary>
        public static float TimeToLand(float startHeight, float groundHeight, float initialVerticalSpeed, float gravity)
        {
            float g = Mathf.Max(0f, gravity);
            float height = startHeight - groundHeight;
            if (height <= 0f || g <= 0f) return 0f;

            float discriminant = initialVerticalSpeed * initialVerticalSpeed + 2f * g * height;
            if (discriminant < 0f) return 0f;

            return (initialVerticalSpeed + Mathf.Sqrt(discriminant)) / g;
        }

        /// <summary>落地自转角：随落地后经过的时间线性增长。</summary>
        public static float LandedRotation(float degreesPerSecond, float elapsed) =>
            elapsed <= 0f ? 0f : degreesPerSecond * elapsed;

        /// <summary>初速的水平分量长度（诊断/测试用）。</summary>
        public static float HorizontalSpeed(Vector3 velocity) =>
            new Vector2(velocity.x, velocity.z).magnitude;

        /// <summary>初速的仰角（度），从水平面量起（诊断/测试用）。</summary>
        public static float LaunchAngleDegrees(Vector3 velocity) =>
            Mathf.Atan2(velocity.y, HorizontalSpeed(velocity)) * Mathf.Rad2Deg;

        /// <summary>
        /// 一件掉落物的抛射种子：帧号 + 起抛位置 + 本次击杀内的序号三者混合。
        ///
        /// 同帧同位置的多件掉落物**必须**拿到不同种子，否则它们的初速向量完全一致、
        /// 会叠在同一个点上看起来只掉了一件（历史缺陷）。同参数可复现。
        /// </summary>
        public static int SelectionSeed(int frameCount, Vector3 worldStart, int ordinal)
        {
            unchecked
            {
                int hash = worldStart.GetHashCode();
                hash = (hash * 397) ^ frameCount;
                hash = (hash * 397) ^ ordinal;
                return hash;
            }
        }

        /// <summary>
        /// 这件掉落物是否必须被回收。<paramref name="maxSeconds"/> &lt;= 0 表示不设硬上限。
        ///
        /// 硬上限是「父节点被 SetActive(false) 时 Update 不再跑、实例卡在 playing」的兜底：
        /// 没有它，池会在 12 件之后永久占满，表现为「打一会儿就再也不掉东西」。
        /// </summary>
        public static bool ShouldRecycle(float elapsed, float maxSeconds) =>
            elapsed > 0f && maxSeconds > 0f && elapsed >= maxSeconds;
    }
}
