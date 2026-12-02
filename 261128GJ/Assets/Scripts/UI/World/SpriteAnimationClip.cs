using System;
using UnityEngine;

namespace ExpeditionAnew.UI
{
    /// <summary>
    /// 一条 Sprite3D 帧动画资产：帧数组 + 播放节奏。可以在 Inspector 里拖拽替换、在多个角色间复用。
    ///
    /// 帧来源是预导出的等宽网格 PNG 切片（同一动画全部帧共用一张贴图），
    /// 所以「换帧」= 换 <c>_MainTex_ST</c>，而不是换贴图。
    ///
    /// 本类型**不包含播放状态**，也不认识状态机；状态机只通过 <see cref="id"/> 查表。
    /// </summary>
    [CreateAssetMenu(menuName = "Expedition/Animation/Clip", fileName = "Clip")]
    public sealed class SpriteAnimationClip : ScriptableObject
    {
        [Tooltip("状态机 / 播放器用来查表的键，例如 idle / walk / attack / hit。")]
        public string id;

        [Tooltip("帧列表，顺序即播放顺序。网格填充时按 rect 阅读顺序写入。")]
        public Sprite[] frames;

        [Tooltip("每秒帧数。Aseprite 导出每帧 100ms，即 10 fps。")]
        public float fps = 10f;

        [Tooltip("循环播放。关闭后播完停在最后一帧并触发 AnimationCompleted。")]
        public bool loop = true;

        [Tooltip("逐帧时长（秒）。留空表示所有帧都用 1/fps；非空时长度必须等于 frames.Length，否则整组丢弃。")]
        public float[] frameDurations;

        /// <summary>有效帧数（已剔除空引用）。</summary>
        public int FrameCount => frames != null ? frames.Length : 0;

        /// <summary>单帧时长（秒）。越界、缺帧、非法 fps 都安全退回 <c>1/fps</c> 的兜底值。</summary>
        public float DurationOf(int index)
        {
            float fallback = FallbackFrameDuration;

            if (frameDurations == null || frames == null ||
                index < 0 || index >= frames.Length || index >= frameDurations.Length)
            {
                return fallback;
            }

            float duration = frameDurations[index];
            return duration > 0f && !float.IsInfinity(duration) ? duration : fallback;
        }

        /// <summary>总时长（秒）。</summary>
        public float TotalDuration
        {
            get
            {
                int count = FrameCount;
                float total = 0f;
                for (int i = 0; i < count; i++)
                {
                    total += DurationOf(i);
                }

                return total;
            }
        }

        /// <summary>兜底单帧时长：<c>1/fps</c>，fps 非法时退回 0.1 秒（即 Aseprite 导出的 100ms）。</summary>
        public float FallbackFrameDuration
        {
            get
            {
                if (!(fps > 0f) || float.IsInfinity(fps))
                {
                    return 0.1f;
                }

                return 1f / fps;
            }
        }

        /// <summary>
        /// 自愈：剔除空帧；<c>frameDurations</c> 长度与帧数不符时整组丢弃（长度不符说明数据已错位，
        /// 逐条对齐比整组丢弃更容易产生静默错帧）。<c>fps</c> 非法时回落到 10。
        /// </summary>
        public void Validate()
        {
            if (!(fps > 0f) || float.IsInfinity(fps))
            {
                fps = 10f;
            }

            if (frameDurations != null && frames != null && frameDurations.Length != frames.Length)
            {
                frameDurations = null;
            }

            if (frames == null)
            {
                return;
            }

            int write = 0;
            for (int read = 0; read < frames.Length; read++)
            {
                if (frames[read] == null)
                {
                    continue;
                }

                if (write != read)
                {
                    frames[write] = frames[read];
                }

                write++;
            }

            if (write == frames.Length)
            {
                return;
            }

            if (write == 0)
            {
                frames = Array.Empty<Sprite>();
            }
            else
            {
                Sprite[] trimmed = new Sprite[write];
                Array.Copy(frames, trimmed, write);
                frames = trimmed;
            }

            // 剔除空帧后帧数与 durations 不再对应，同样整组丢弃。
            frameDurations = null;
        }
    }
}
