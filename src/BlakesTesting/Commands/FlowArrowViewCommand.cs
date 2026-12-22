#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using BlakesTesting.Flow;

namespace BlakesTesting.Commands
{
    /// <summary>
    ///     Flow Arrows Only in This View: for arrows already placed in a 3D view (the selected ones, or every one that shows),
    ///     hides them in every other view, or shows them in all views again. Selected arrows become this view's; otherwise an
    ///     arrow that belongs to another view keeps it and goes from this one.
    /// </summary>
    [Transaction(TransactionMode.Manual)]
    public class FlowArrowsOnlyInThisView : IExternalCommand
    {
        private const string Title = "Flow Arrows Only in This View";

        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            UIDocument? uidoc = commandData.Application.ActiveUIDocument;
            if (uidoc == null)
            {
                message = "Open a model first.";
                return Result.Cancelled;
            }

            Document doc = uidoc.Document;
            View view = doc.ActiveView;
            if (!(view is View3D) || view.IsTemplate)
            {
                TaskDialog.Show(Title, "Open the 3D view the arrows belong to and run this there. Arrows placed in a plan, section or elevation only ever show in that view.");
                return Result.Cancelled;
            }

            (List<Autodesk.Revit.DB.Group> groups, List<ElementId> loose) = FlowArrowDrawing.Find(doc, view);
            bool onlySelected = FlowArrowDrawing.Restrict(uidoc.Selection.GetElementIds(), ref groups, ref loose);
            List<Autodesk.Revit.DB.Group> orphans = FlowArrowVisibility.Orphans(doc);
            if (groups.Count + orphans.Count == 0)
            {
                TaskDialog.Show(Title, "There are no grouped flow arrows in " + view.Name + ".");
                return Result.Cancelled;
            }

            TaskDialog ask = new TaskDialog(Title)
            {
                MainInstruction = groups.Count + " flow arrow(s) " + FlowArrowTargets.Where(view, onlySelected),
                MainContent = orphans.Count > 0 ? orphans.Count + " more belong to a view that has been deleted, so they are hidden everywhere. \"Show in all views\" brings those back too." : "",
                CommonButtons = TaskDialogCommonButtons.Cancel,
            };
            if (groups.Count > 0)
                ask.AddCommandLink(TaskDialogCommandLinkId.CommandLink1, "Show only in this view", onlySelected
                    ? "Hides them in every other 3D view, plan, section and elevation."
                    : "Hides them in every other 3D view, plan, section and elevation. Arrows that were placed for another view stay with that one and go from here.");
            ask.AddCommandLink(TaskDialogCommandLinkId.CommandLink2, "Show in all views", "Takes the hiding off again.");
            TaskDialogResult choice = ask.Show();

            VisibilityResult result;
            using (TransactionGroup all = new TransactionGroup(doc, Title))
            {
                all.Start();
                if (choice == TaskDialogResult.CommandLink1)
                {
                    using (Transaction t = new Transaction(doc, Title))
                    {
                        t.Start();
                        QuietGroupWarning.On(t);
                        FlowArrowVisibility.SetOwner(groups.Where(g => onlySelected || !FlowArrowVisibility.HasLiveOwner(doc, g)), view.Id);
                        t.Commit();
                    }

                    result = FlowArrowVisibility.Sweep(doc);
                }
                else if (choice == TaskDialogResult.CommandLink2)
                {
                    result = FlowArrowVisibility.ShowEverywhere(doc, groups.Concat(orphans.Where(o => groups.All(g => g.Id != o.Id))).ToList());
                }
                else
                {
                    all.RollBack();
                    return Result.Cancelled;
                }

                all.Assimilate();
            }

            StringBuilder sb = new StringBuilder();
            sb.AppendLine((choice == TaskDialogResult.CommandLink1 ? "Hidden in " : "Shown again in ") + result.Views + " view(s).");
            string trouble = result.Describe();
            if (trouble.Length > 0) sb.AppendLine(trouble);
            if (loose.Count > 0) sb.AppendLine(loose.Count + " loose piece(s) (arrows that were not grouped) were left alone.");
            TaskDialog.Show(Title, sb.ToString().TrimEnd());
            return Result.Succeeded;
        }
    }
}
