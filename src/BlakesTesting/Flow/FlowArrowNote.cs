#nullable enable
using System.Text.RegularExpressions;

namespace BlakesTesting.Flow
{
    /// <summary>
    ///     What an arrow's group remembers in its Comments: "Flow Arrow pipe=123 view=456", the pipe it is on and, for a 3D
    ///     arrow meant for one view only, that view. No Revit types, so it is tested without Revit.
    /// </summary>
    public static class FlowArrowNote
    {
        private static readonly Regex Pipe = new Regex(@"\bpipe=(\d+)", RegexOptions.Compiled);
        private static readonly Regex View = new Regex(@"\bview=(\d+)", RegexOptions.Compiled);
        private static readonly Regex ViewPart = new Regex(@"\s*\bview=\d+", RegexOptions.Compiled);

        public static string Build(string mark, string? pipeId, string? viewId) =>
            WithView(mark + (pipeId == null ? "" : " pipe=" + pipeId), viewId);

        public static string? PipeId(string? note) => Read(Pipe, note);

        /// <summary>The one view the arrow shows in, or null when it shows in all of them.</summary>
        public static string? ViewId(string? note) => Read(View, note);

        /// <summary>The note with its view replaced, or taken off when <paramref name="viewId"/> is null.</summary>
        public static string WithView(string note, string? viewId) =>
            ViewPart.Replace(note, "") + (viewId == null ? "" : " view=" + viewId);

        private static string? Read(Regex what, string? note)
        {
            Match m = what.Match(note ?? string.Empty);
            return m.Success ? m.Groups[1].Value : null;
        }
    }
}
