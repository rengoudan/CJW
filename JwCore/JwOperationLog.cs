namespace JwCore
{
    /// <summary>
    /// 2026年12月24日 操作履歴：誰が・いつ・何をどう変えたか。1 回の操作で 1 行（SQL Server だけの表。SQLite には作らない）。
    /// 書き込みは JwDataContext.Audit.cs が業務データと同じトランザクションで行う。
    /// </summary>
    public class JwOperationLog
    {
        public long Id { get; set; }

        /// <summary>SQL Server の時刻（各 PC の時計のずれに左右されない）。</summary>
        public DateTime Time { get; set; }

        public long UserId { get; set; }

        /// <summary>操作した時点の氏名（後で利用者を削除しても残る）。</summary>
        public string UserName { get; set; } = "";

        public string MachineName { get; set; } = "";

        /// <summary>追加・変更・削除・図面取込・同期。</summary>
        public string Action { get; set; } = "";

        /// <summary>対象（例：「梁 B12」「材料 3件」）。</summary>
        public string Target { get; set; } = "";

        public long? ProjectId { get; set; }

        public string ProjectName { get; set; } = "";

        public string? FloorId { get; set; }

        public string FloorName { get; set; } = "";

        /// <summary>変更前 → 変更後（複数行）。</summary>
        public string Detail { get; set; } = "";
    }

    /// <summary>2026年12月24日 ローカル（SQLite）のデータを SQL Server へ同期した記録。1 台につき 1 回だけ同期する（SQL Server だけの表）。</summary>
    public class JwLocalSync
    {
        public long Id { get; set; }

        /// <summary>同期元（PC とデータベースファイルの場所から作る。LocalDataSync.SourceKey）。</summary>
        public string SourceKey { get; set; } = "";

        public string MachineName { get; set; } = "";

        public long UserId { get; set; }

        public string UserName { get; set; } = "";

        public DateTime Time { get; set; }

        public string Summary { get; set; } = "";
    }
}
