using System;
using UnityEngine;

namespace ExpeditionAnew.UI
{
    /// <summary>
    /// 一个角色可用的全部动画 clip 的注册表。播放器与状态机都只认 <see cref="SpriteAnimationClip.id"/>，
    /// 于是「换哪套动画」就是换一个资产引用，不需要动任何代码或场景字段。
    /// </summary>
    [CreateAssetMenu(menuName = "Expedition/Animation/Library", fileName = "AnimationLibrary")]
    public sealed class SpriteAnimationLibrary : ScriptableObject
    {
        [Tooltip("可用动画。null 项会被自动剔除。")]
        public SpriteAnimationClip[] clips;

        [Tooltip("默认播放的 clip id（组件启用时自动播）。留空则不自动播放。")]
        public string defaultClipId;

        /// <summary>全部非空 clip 的 id（顺序与 <see cref="clips"/> 一致）。</summary>
        public string[] ClipIds
        {
            get
            {
                if (clips == null || clips.Length == 0)
                {
                    return Array.Empty<string>();
                }

                int count = 0;
                for (int i = 0; i < clips.Length; i++)
                {
                    if (clips[i] != null)
                    {
                        count++;
                    }
                }

                if (count == 0)
                {
                    return Array.Empty<string>();
                }

                var ids = new string[count];
                int write = 0;
                for (int i = 0; i < clips.Length; i++)
                {
                    if (clips[i] != null)
                    {
                        ids[write++] = clips[i].id;
                    }
                }

                return ids;
            }
        }

        /// <summary>按 id 线性查表；数量少，不值得建字典。未命中返回 null。</summary>
        public SpriteAnimationClip Find(string clipId)
        {
            if (clips == null || string.IsNullOrEmpty(clipId))
            {
                return null;
            }

            for (int i = 0; i < clips.Length; i++)
            {
                SpriteAnimationClip clip = clips[i];
                if (clip != null && clip.id == clipId)
                {
                    return clip;
                }
            }

            return null;
        }

        private void OnValidate()
        {
            RemoveNullEntries();
        }

        /// <summary>剔除 null 项；返回是否改动过。</summary>
        public bool RemoveNullEntries()
        {
            if (clips == null || clips.Length == 0)
            {
                return false;
            }

            int write = 0;
            for (int read = 0; read < clips.Length; read++)
            {
                if (clips[read] == null)
                {
                    continue;
                }

                if (write != read)
                {
                    clips[write] = clips[read];
                }

                write++;
            }

            if (write == clips.Length)
            {
                return false;
            }

            if (write == 0)
            {
                clips = Array.Empty<SpriteAnimationClip>();
            }
            else
            {
                var trimmed = new SpriteAnimationClip[write];
                Array.Copy(clips, trimmed, write);
                clips = trimmed;
            }

            return true;
        }
    }
}
