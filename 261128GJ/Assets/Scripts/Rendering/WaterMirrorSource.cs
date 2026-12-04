using UnityEngine;

namespace ExpeditionAnew.Rendering
{
    // 把「场景里湖面节点」的世界高度每帧同步成全局 shader 常量。
    //
    // 水面高度**只来自场景摆放**：代码里不写任何默认值或兜底数值。
    // 水面以上的精灵 shader 用这个值在顶点着色器里做镜像，
    // 水面材质用它把自己裁在水面线以下。
    // ExecuteAlways：编辑态（非播放）也要把水面高度写进全局常量。
    // 否则打开场景后 _WaterPlaneY 还是 0 / 上一次的值，倒影会镜像到错误的平面。
    [ExecuteAlways]
    [DisallowMultipleComponent]
    public sealed class WaterMirrorSource : MonoBehaviour
    {
        // 场景里代表湖面的节点（水面 quad）。为空就 LogError 并跳过，不运行时补建。
        [SerializeField]
        private Transform waterPlane;

        // 触发倒影的那台相机（场景内 /Game/GameCamera）。
        //
        // 为什么放在场景脚本上而不是 WaterReflectionFeature 里：
        //   该 Feature 是 PC_Renderer.asset 的 sub-asset，Unity 无法把「资产 → 场景对象」
        //   的引用序列化下来（落盘只会得到 fileID: 0，SetDirty/SaveAssets 也救不回来）。
        //   场景脚本引用同场景对象是合法且稳定持久化的，所以相机留在场景侧，
        //   资产侧只读本类的静态门控 ActiveCamera。
        //
        // 为什么不用 Camera.main：AGENTS.md §5 禁止 GameObject.Find* 一类的运行时查找，
        // 这里必须靠 Inspector 显式注入，缺引用就报错，不做任何兜底查找。
        [SerializeField]
        private Camera mirrorCamera;

        // 倒影 pass 的相机门控。由场景里的 WaterMirrorSource 在 OnEnable/OnDisable 维护；
        // 同一个场景只会有一个水面宿主，因此用静态单值即可（多个实例时后者覆盖前者，
        // 属于场景接线错误，不在这里做仲裁）。
        public static Camera ActiveCamera { get; private set; }

        // 关掉后不再每帧写全局常量（水面静止时省一次 setter）。
        [SerializeField]
        private bool autoUpdate = true;

        private static readonly int k_WaterPlaneYId = Shader.PropertyToID("_WaterPlaneY");

        // 引用缺失只报一次，避免每帧刷日志（每帧一条 LogError 会淹没其它诊断）。
        private bool m_LoggedMissingPlane;
        private bool m_LoggedMissingCamera;

        // 编辑态：进入脚本 / Inspector 改值后立刻同步一次，不必等 LateUpdate。
        private void OnEnable()
        {
            // ExecuteAlways 下 OnEnable 会反复触发，因此缺失只报一次。
            if (mirrorCamera == null)
            {
                if (!m_LoggedMissingCamera)
                {
                    m_LoggedMissingCamera = true;
                    Debug.LogError(
                        "[WaterMirrorSource] mirrorCamera 未引用（应为场景里的 /Game/GameCamera），" +
                        "水面倒影不会渲染。代码不会退回 Camera.main，请在 Inspector 里显式指定。",
                        this);
                }
            }
            else
            {
                m_LoggedMissingCamera = false;
            }

            ActiveCamera = mirrorCamera;
            ApplyNow();
        }

        private void OnDisable()
        {
            // 只清理自己写进去的门控，避免误伤别的实例。
            if (ActiveCamera == mirrorCamera)
                ActiveCamera = null;
        }

        // 编辑态：Inspector 里拖动湖面或改引用后立刻同步。
        private void OnValidate()
        {
            ApplyNow();
        }

        private void LateUpdate()
        {
            if (!autoUpdate)
                return;

            if (waterPlane == null)
            {
                if (!m_LoggedMissingPlane)
                {
                    m_LoggedMissingPlane = true;
                    Debug.LogError(
                        "[WaterMirrorSource] waterPlane 未引用场景里的湖面节点，水面高度不会写入 " +
                        "_WaterPlaneY，倒影与水面裁剪都会失效。请在 Inspector 里指向湖面 Transform。",
                        this);
                }
                return;
            }

            m_LoggedMissingPlane = false;
            Shader.SetGlobalFloat(k_WaterPlaneYId, waterPlane.position.y);
        }

        // 让外部（例如编辑器工具或场景切换）不经过 LateUpdate 也能立刻同步一次。
        // OnEnable / OnValidate 也走这里；null 时同样只报一次，避免 ExecuteAlways 下
        // 每次 Inspector 改动 / 域重载都刷一条 LogError。
        public void ApplyNow()
        {
            if (waterPlane == null)
            {
                if (!m_LoggedMissingPlane)
                {
                    m_LoggedMissingPlane = true;
                    Debug.LogError(
                        "[WaterMirrorSource] waterPlane 未引用，无法同步 _WaterPlaneY。" +
                        "请在 Inspector 里指向场景里的湖面 Transform。",
                        this);
                }
                return;
            }

            m_LoggedMissingPlane = false;
            Shader.SetGlobalFloat(k_WaterPlaneYId, waterPlane.position.y);
        }
    }
}
