using System;
using System.IO;
using System.Text;
using ExpeditionAnew.Core;
using Newtonsoft.Json;

namespace ExpeditionAnew.Gameplay
{
    public sealed class ProfileStore
    {
        public string PathName { get; }
        private readonly ExpeditionRules rules;
        public bool HasBackup => File.Exists(PathName + ".bak");

        public ProfileStore(string directory, ExpeditionRules rules)
        {
            PathName = Path.Combine(directory, "expedition-v1.json");
            this.rules = rules;
        }

        public PlayerProfile Load()
        {
            try
            {
                return Read(PathName);
            }
            catch (FileNotFoundException) { return new PlayerProfile(); }
            catch (DirectoryNotFoundException) { return new PlayerProfile(); }
            catch (Exception ex) when (ex is JsonException || ex is InvalidDataException)
            {
                string copy = PathName + ".corrupt";
                if (!File.Exists(copy)) File.Copy(PathName, copy);
                throw new InvalidDataException("本地存档无法读取，原文件已保留。请检查存档或从备份恢复。", ex);
            }
        }

        private PlayerProfile Read(string path)
        {
            var profile = JsonConvert.DeserializeObject<PlayerProfile>(File.ReadAllText(path, Encoding.UTF8));
            if (profile == null) throw new InvalidDataException("存档为空");
            profile.Validate(rules);
            return profile;
        }

        /// <summary>
        /// 删除主档、备份、损坏隔离档以及残留的临时文件；目录本身保留。
        /// 删除后调用方必须自行重建内存中的 <see cref="PlayerProfile"/>，本方法不负责。
        /// 文件不存在时静默跳过；被占用或无权限时由文件系统异常上抛，调用方须处理。
        /// </summary>
        public void DeleteAll()
        {
            DeleteIfExists(PathName);
            DeleteIfExists(PathName + ".bak");
            DeleteIfExists(PathName + ".corrupt");
            string directory = Path.GetDirectoryName(PathName);
            if (Directory.Exists(directory))
                foreach (string leftover in Directory.GetFiles(directory, Path.GetFileName(PathName) + ".*.tmp"))
                    DeleteIfExists(leftover);
        }

        private static void DeleteIfExists(string path)
        {
            if (File.Exists(path)) File.Delete(path);
        }

        public void RestoreBackup() => Write(Read(PathName + ".bak"), null);

        public void Save(PlayerProfile profile) => Write(profile, PathName + ".bak");

        private void Write(PlayerProfile profile, string backupPath)
        {
            profile.Validate(rules);
            var bytes = Encoding.UTF8.GetBytes(JsonConvert.SerializeObject(profile));
            Directory.CreateDirectory(Path.GetDirectoryName(PathName));
            string temporary = PathName + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    stream.Write(bytes, 0, bytes.Length);
                    stream.Flush(true);
                }
                if (File.Exists(PathName)) File.Replace(temporary, PathName, backupPath);
                else File.Move(temporary, PathName);
            }
            finally { if (File.Exists(temporary)) File.Delete(temporary); }
        }
    }
}
