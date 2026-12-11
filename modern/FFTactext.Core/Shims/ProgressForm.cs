namespace FFTPatcher.TextEditor
{
    /// <summary>
    /// Stand-in for the WinForms progress dialog. Nested types keep the same names the text engine reports through.
    /// </summary>
    internal static class ProgressForm
    {
        public enum Task
        {
            IsDteNeeded,
            CalculateDte,
            GeneratePatch,
            ApplyingPatches
        }

        public enum TaskState
        {
            NotStarted,
            Starting,
            Done
        }

        internal struct FileProgress
        {
            public ISerializableFile File { get; set; }
            public Task Task { get; set; }
            public TaskState State { get; set; }
            public int BytesLeft { get; set; }
        }
    }
}
