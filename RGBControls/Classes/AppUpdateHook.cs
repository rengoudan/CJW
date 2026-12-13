namespace RGBControls.Classes
{
    /// <summary>
    /// 2026年12月13日 ヘッダーの「バージョン情報・アップデート」ボタンから、RGBJWMain の更新処理（Velopack）を呼ぶための口。
    /// Velopack は RGBJWMain だけが参照しているので、RGBJWMain/Program.cs が起動時にここへ設定する。
    /// </summary>
    public static class AppUpdateHook
    {
        /// <summary>バージョン情報・更新確認の画面を開く。</summary>
        public static Action<IWin32Window>? ShowDialog { get; set; }

        /// <summary>バックグラウンドで更新を確認し、新しい版があればその版番号を返す（無い・確認できない・開発版なら null）。</summary>
        public static Func<Task<string?>>? CheckAvailableAsync { get; set; }
    }
}
