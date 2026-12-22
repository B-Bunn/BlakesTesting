#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;

namespace BlakesTesting.Flow
{
    /// <summary>What hiding or showing arrows did.</summary>
    internal sealed class VisibilityResult
    {
        /// <summary>Views changed.</summary>
        public int Views { get; set; }

        /// <summary>Views that needed changing but could not be: another person has them checked out, or Revit refused.</summary>
        public List<string> Blocked { get; } = new List<string>();

        /// <summary>Why nothing was saved, or null.</summary>
        public string? Problem { get; set; }

        public string Describe()
        {
            if (Problem != null) return "They could not be hidden in the other views: " + Problem;
            if (Blocked.Count == 0) return "";
            return Blocked.Count + " view(s) could not be changed (someone else has them, or Revit refused): " + string.Join(", ", Blocked.Take(5))
                   + (Blocked.Count > 5 ? "..." : "") + ". Run Flow Arrows Only in This View again later.";
        }
    }

    /// <summary>
    ///     Keeps a 3D view's arrows to the view they were placed in. They are model lines, which Revit shows in every view,
    ///     so each arrow's group remembers its view (<see cref="FlowArrowNote"/>) and is hidden, by element, in every other
    ///     3D view, plan, section and elevation. A view made later shows them until the next <see cref="Sweep"/>.
    /// </summary>
    internal static class FlowArrowVisibility
    {
        /// <summary>Hides every arrow that has a view of its own in all the others, in a transaction of its own.</summary>
        public static VisibilityResult Sweep(Document doc)
        {
            Dictionary<string, View> views = Views(doc);
            List<(Autodesk.Revit.DB.Group Group, string Owner)> owned = new List<(Autodesk.Revit.DB.Group, string)>();
            foreach (Autodesk.Revit.DB.Group g in Arrows(doc))
            {
                string? owner = Owner(g);
                if (owner != null && views.ContainsKey(owner)) owned.Add((g, owner));
            }

            return Change(doc, "Hide flow arrows in other views", views, (view, id) =>
                owned.Where(o => o.Owner != id && !o.Group.IsHidden(view)).SelectMany(o => Pieces(doc, o.Group))
                    .Where(e => !e.IsHidden(view) && e.CanBeHidden(view)).Select(e => e.Id).ToList(),
                (view, ids) => view.HideElements(ids));
        }

        /// <summary>Shows these arrows in every view again and forgets their own view, in a transaction of its own.</summary>
        public static VisibilityResult ShowEverywhere(Document doc, IList<Autodesk.Revit.DB.Group> groups)
        {
            List<Element> pieces = groups.SelectMany(g => Pieces(doc, g)).ToList();
            return Change(doc, "Show flow arrows in all views", Views(doc),
                (view, id) => pieces.Where(e => e.IsHidden(view)).Select(e => e.Id).ToList(),
                (view, ids) => view.UnhideElements(ids),
                () => SetOwner(groups, null));
        }

        /// <summary>Writes the arrows' own view on them (null = none). Call it inside a transaction.</summary>
        public static void SetOwner(IEnumerable<Autodesk.Revit.DB.Group> groups, ElementId? viewId)
        {
            foreach (Autodesk.Revit.DB.Group g in groups)
                FlowArrowDrawing.SetComment(g, FlowArrowNote.WithView(FlowArrowDrawing.CommentOf(g) ?? FlowArrowDrawing.Mark, viewId?.ToString()));
        }

        /// <summary>Arrows whose own view has been deleted, so they are hidden in every view there is.</summary>
        public static List<Autodesk.Revit.DB.Group> Orphans(Document doc)
        {
            Dictionary<string, View> views = Views(doc);
            return Arrows(doc).Where(g => Owner(g) is string owner && !views.ContainsKey(owner)).ToList();
        }

        /// <summary>The id of the arrow's own view when that view still exists.</summary>
        public static bool HasLiveOwner(Document doc, Autodesk.Revit.DB.Group g) => Owner(g) is string owner && Views(doc).ContainsKey(owner);

        private static string? Owner(Autodesk.Revit.DB.Group g) => FlowArrowNote.ViewId(FlowArrowDrawing.CommentOf(g));

        private static IEnumerable<Autodesk.Revit.DB.Group> Arrows(Document doc) =>
            new FilteredElementCollector(doc).OfClass(typeof(Autodesk.Revit.DB.Group)).Cast<Autodesk.Revit.DB.Group>()
                .Where(g => g.GroupType != null && g.GroupType.Name.StartsWith(FlowArrowDrawing.GroupPrefix, StringComparison.Ordinal));

        /// <summary>The group and its members: both are hidden, so an arrow taken apart and regrouped by Flip or Recolor stays hidden.</summary>
        private static IEnumerable<Element> Pieces(Document doc, Autodesk.Revit.DB.Group g) =>
            g.GetMemberIds().Select(id => doc.GetElement(id)).Where(e => e != null).Concat(new Element[] { g });

        /// <summary>The views model lines show in, by id.</summary>
        private static Dictionary<string, View> Views(Document doc) =>
            new FilteredElementCollector(doc).OfClass(typeof(View)).Cast<View>()
                .Where(v => !v.IsTemplate && (v is View3D || v is ViewPlan || v is ViewSection))
                .ToDictionary(v => v.Id.ToString(), v => v);

        private static VisibilityResult Change(Document doc, string name, Dictionary<string, View> views,
            Func<View, string, List<ElementId>> find, Action<View, List<ElementId>> apply, Action? also = null)
        {
            VisibilityResult result = new VisibilityResult();
            List<(View View, List<ElementId> Ids)> work = new List<(View, List<ElementId>)>();
            foreach (KeyValuePair<string, View> v in views)
            {
                List<ElementId> ids = find(v.Value, v.Key);
                if (ids.Count == 0) continue;
                if (doc.IsWorkshared && WorksharingUtils.GetCheckoutStatus(doc, v.Value.Id) == CheckoutStatus.OwnedByOtherUser) result.Blocked.Add(v.Value.Name);
                else work.Add((v.Value, ids));
            }

            if (work.Count == 0 && also == null) return result;
            try
            {
                using (Transaction t = new Transaction(doc, name))
                {
                    t.Start();
                    QuietGroupWarning.On(t);
                    also?.Invoke();
                    foreach ((View view, List<ElementId> ids) in work)
                    {
                        try
                        {
                            apply(view, ids);
                            result.Views++;
                        }
                        catch (Autodesk.Revit.Exceptions.ArgumentException)
                        {
                            result.Blocked.Add(view.Name);
                        }
                    }

                    if (t.Commit() != TransactionStatus.Committed) result.Problem = "Revit did not accept the change.";
                }
            }
            catch (Autodesk.Revit.Exceptions.ApplicationException ex)
            {
                result.Problem = ex.Message;
            }

            return result;
        }
    }
}
