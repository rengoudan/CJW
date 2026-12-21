using JwCore;
using JwSharedConfig.Config;
using JwSharedConfig.Models;

namespace RGBControls.Classes
{
    /// <summary>
    /// 2026年12月5日 工事の作業フォルダ（本機の appconfig.json に保存。データベースは使わない）。
    /// ・ソフト全体の出力フォルダ（ExportRoot）を 1 つ設定する。
    /// ・工事の作業フォルダは「自分で選んだフォルダ」か、既定の「出力フォルダ\工事名」。
    ///   一度決まったら ProjectFolders に固定し、工事名や出力フォルダを変えても動かさない（階名の変更も同じ考え方）。
    /// ・出力先は「作業フォルダ\階名\jww｜csv｜excel」。ファイル名は従来のまま。
    /// 出力フォルダが未設定で、利用者が設定しなかったときは null を返し、呼び出し側は従来どおりフォルダを選ばせる。
    /// </summary>
    internal static class ProjectWorkFolder
    {
        public enum Kind { Jww, Csv, Excel }

        /// <summary>梁図（1 本 1 ファイル）は jww の下のこのフォルダへ。</summary>
        public const string BeamFolderName = "梁図";

        private static UiSettings Ui => AppConfigManager.Current.Ui;

        #region 設定

        /// <summary>ソフト全体の出力フォルダ（未設定なら null）。</summary>
        public static string? ExportRoot
        {
            get
            {
                try { return string.IsNullOrWhiteSpace(Ui.ExportRoot) ? null : Ui.ExportRoot; }
                catch { return null; }
            }
        }

        /// <summary>2026年12月15日 出力フォルダを変えた（「設定」画面・顶部栏の表示を更新する）。</summary>
        public static event Action? ExportRootChanged;

        public static void SetExportRoot(string folder)
        {
            Ui.ExportRoot = folder;
            Save();
            ExportRootChanged?.Invoke();
        }

        /// <summary>出力フォルダを選ぶ（OK なら保存して true）。</summary>
        public static bool PickExportRoot(IWin32Window? owner)
        {
            using var d = new FolderBrowserDialog { Description = "ソフトの出力フォルダを選択してください（工事ごとに「工事名」フォルダを作ります）", UseDescriptionForTitle = true };
            if (ExportRoot is { } cur && Directory.Exists(cur)) d.SelectedPath = cur;
            if (d.ShowDialog(owner) != DialogResult.OK) return false;
            SetExportRoot(d.SelectedPath);
            return true;
        }

        /// <summary>固定済みの作業フォルダ（無ければ null）。</summary>
        public static string? GetStored(long projectId)
        {
            try { return Ui.ProjectFolders.TryGetValue(projectId.ToString(), out var p) && !string.IsNullOrWhiteSpace(p) ? p : null; }
            catch { return null; }
        }

        /// <summary>作業フォルダを固定する。null なら固定を外す（既定に戻す）。</summary>
        public static void SetStored(long projectId, string? folder)
        {
            var key = projectId.ToString();
            if (string.IsNullOrWhiteSpace(folder)) Ui.ProjectFolders.Remove(key);
            else Ui.ProjectFolders[key] = folder;
            Save();
        }

        /// <summary>既定の作業フォルダ「出力フォルダ\工事名」（出力フォルダ未設定なら null）。</summary>
        public static string? DefaultFor(string? projectName)
        {
            var root = ExportRoot;
            return root == null ? null : Path.Combine(root, SafeName(string.IsNullOrWhiteSpace(projectName) ? "工事" : projectName));
        }

        /// <summary>今の作業フォルダ（固定済み → 既定）。表示・リンク用で、設定は変えない。</summary>
        public static string? Peek(JwProjectMainData? main)
        {
            if (main == null) return null;
            return GetStored(main.Id) ?? DefaultFor(main.ProjectName);
        }

        /// <summary>
        /// 出力に使う作業フォルダを決める。固定済みならそれ、無ければ既定を固定して返す。
        /// 出力フォルダが未設定ならその場で設定を促し、設定しなければ null（呼び出し側は従来のフォルダ選択へ）。
        /// </summary>
        public static string? Resolve(IWin32Window? owner, JwProjectMainData? main)
        {
            if (main == null) return null;
            var stored = GetStored(main.Id);
            if (stored != null) return stored;
            if (ExportRoot == null)
            {
                if (MessageBox.Show(owner, "ソフトの出力フォルダが未設定です。今設定しますか？\n（「いいえ」なら今回は出力先を手動で選びます）",
                        "出力フォルダ", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return null;
                if (!PickExportRoot(owner)) return null;
            }
            var folder = DefaultFor(main.ProjectName)!;
            SetStored(main.Id, folder);
            return folder;
        }

        /// <summary>
        /// 梁 1 本の出力用：その梁の階と工事の作業フォルダ。階が分からない（未保存の梁など）・作業フォルダなしなら null（従来どおり選ぶ）。
        /// </summary>
        public static async Task<(string Work, string Floor)?> ResolveForBeamAsync(IWin32Window? owner, JwProjectSubData? sub, string? beamId)
        {
            try
            {
                var svc = JwServices.ServiceFactory.GetInstance().CreateJwProjectMainService();
                if (sub == null && !string.IsNullOrEmpty(beamId))
                {
                    var bd = svc.FindBeamDataById(beamId);
                    if (bd != null && !string.IsNullOrEmpty(bd.JwProjectSubDataId))
                        sub = await svc.FindSubData(s => s.Id == bd.JwProjectSubDataId);
                }
                if (sub == null) return null;
                var main = sub.JwProjectMainData ?? await svc.GetByIdAsync(sub.JwProjectMainDataId);
                var work = Resolve(owner, main);
                return work == null ? null : (work, sub.FloorName ?? "");
            }
            catch (Exception ex)
            {
                JwLogging.AppLog.Warn(ex, "梁の作業フォルダを決められませんでした {Beam}", beamId);
                return null;
            }
        }

        private static void Save()
        {
            try { AppConfigManager.Save(); }
            catch (Exception ex) { JwLogging.AppLog.Warn(ex, "作業フォルダ設定の保存に失敗"); }
        }

        #endregion

        #region パス

        /// <summary>フォルダ名に使えない文字を全角に置き換える。</summary>
        public static string SafeName(string name)
        {
            var s = name.Trim();
            foreach (var c in Path.GetInvalidFileNameChars())
            {
                if (s.IndexOf(c) < 0) continue;
                s = s.Replace(c, c switch
                {
                    '\\' => '＼', '/' => '／', ':' => '：', '*' => '＊', '?' => '？',
                    '"' => '”', '<' => '＜', '>' => '＞', '|' => '｜', _ => '_',
                });
            }
            s = s.TrimEnd('.', ' ');
            return s.Length == 0 ? "_" : s;
        }

        public static string KindFolderName(Kind kind) => kind switch { Kind.Jww => "jww", Kind.Csv => "csv", _ => "excel" };

        public static string FloorDir(string projectFolder, string? floorName, Kind kind) =>
            Path.Combine(projectFolder, SafeName(floorName ?? ""), KindFolderName(kind));

        public static string BeamDir(string projectFolder, string? floorName) =>
            Path.Combine(FloorDir(projectFolder, floorName, Kind.Jww), BeamFolderName);

        // ファイル名は従来のまま
        public static string TopFileName(JwProjectSubData sub) => sub.FloorName + " 上F孔伏図.jww";
        public static string BottomFileName(JwProjectSubData sub) => sub.FloorName + " 下F孔伏図.jww";
        public static string BraceFileName(JwProjectSubData sub) => string.Format("{0}_ブレース施工図.jww", sub.FloorName);
        public static string KanamonoFileName(JwProjectSubData sub) => string.Format("{0}_金物伏図.jww", sub.FloorName); // 2026年12月21日
        public static string CsvFileName(JwProjectSubData sub) => string.Format("{0}-3015-2.csv", sub.FloorName);

        #endregion

        #region 上書き確認・フォルダを開く

        /// <summary>同名ファイルがあれば上書きを確認する。書いてよければ true。</summary>
        public static bool ConfirmOverwrite(IWin32Window? owner, string file)
        {
            if (!File.Exists(file)) return true;
            return MessageBox.Show(owner, $"同名のファイルがあります。上書きしますか？\n{file}", "上書きの確認",
                MessageBoxButtons.YesNo, MessageBoxIcon.Warning) == DialogResult.Yes;
        }

        public static bool HasFiles(string dir)
        {
            try { return Directory.Exists(dir) && Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories).Any(); }
            catch { return false; }
        }

        /// <summary>梁図フォルダに既存のファイルがあれば上書きを確認し、よければ中身を空にする。書いてよければ true。</summary>
        public static bool PrepareBeamDir(IWin32Window? owner, string beamDir)
        {
            if (HasFiles(beamDir))
            {
                if (MessageBox.Show(owner, $"梁図が既に出力されています。上書きしますか？\n（フォルダ内の梁図を入れ替えます）\n{beamDir}", "上書きの確認",
                        MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return false;
                Directory.Delete(beamDir, true);
            }
            Directory.CreateDirectory(beamDir);
            return true;
        }

        /// <summary>エクスプローラーで開く。中に出力があれば最新のファイルを選択、無ければフォルダを開く。</summary>
        public static void Reveal(string dir)
        {
            try
            {
                if (!Directory.Exists(dir)) return;
                var latest = new DirectoryInfo(dir).EnumerateFiles("*", SearchOption.AllDirectories)
                                                   .OrderByDescending(f => f.LastWriteTime).FirstOrDefault();
                if (latest != null) System.Diagnostics.Process.Start("explorer.exe", $"/select,\"{latest.FullName}\"");
                else System.Diagnostics.Process.Start("explorer.exe", $"\"{dir}\"");
            }
            catch (Exception ex)
            {
                JwLogging.AppLog.Warn(ex, "フォルダを開けませんでした {Folder}", dir);
            }
        }

        /// <summary>工事の作業フォルダ内の、階ごとの種類フォルダ（作業フォルダ\階\jww など）を列挙する。</summary>
        public static IEnumerable<string> KindDirs(string projectFolder, Kind kind)
        {
            if (!Directory.Exists(projectFolder)) yield break;
            // 2026年12月11日 複数階を 1 つにまとめた CSV は「作業フォルダ\csv」に置かれる（階のフォルダの外）
            var own = Path.Combine(projectFolder, KindFolderName(kind));
            if (Directory.Exists(own)) yield return own;
            foreach (var floor in Directory.EnumerateDirectories(projectFolder))
            {
                var dir = Path.Combine(floor, KindFolderName(kind));
                if (Directory.Exists(dir)) yield return dir;
            }
        }

        /// <summary>工事の作業フォルダの中に、種類（jww/csv/excel）の出力が 1 つでもあるか。</summary>
        public static bool HasKindFiles(string projectFolder, Kind kind)
        {
            try { return KindDirs(projectFolder, kind).Any(HasFiles); }
            catch { return false; }
        }

        /// <summary>工事の種類別の出力を開く。中に出力があれば最新のファイルを選択、無ければ作業フォルダを開く。</summary>
        public static void RevealProject(string projectFolder, Kind kind)
        {
            try
            {
                var latest = KindDirs(projectFolder, kind)
                    .SelectMany(d => new DirectoryInfo(d).EnumerateFiles("*", SearchOption.AllDirectories))
                    .OrderByDescending(f => f.LastWriteTime).FirstOrDefault();
                if (latest != null) System.Diagnostics.Process.Start("explorer.exe", $"/select,\"{latest.FullName}\"");
                else OpenFolder(projectFolder);
            }
            catch (Exception ex)
            {
                JwLogging.AppLog.Warn(ex, "フォルダを開けませんでした {Folder}", projectFolder);
            }
        }

        public static void OpenFolder(string dir)
        {
            try
            {
                Directory.CreateDirectory(dir);
                System.Diagnostics.Process.Start("explorer.exe", $"\"{dir}\"");
            }
            catch (Exception ex)
            {
                JwLogging.AppLog.Warn(ex, "フォルダを開けませんでした {Folder}", dir);
            }
        }

        #endregion
    }
}
