// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Hands the Arrangement's lanes to Modular (specs/164): the timeline under the graph, its stored
// height, and the automation items on the controls of its nodes. The main window calls it once.

using Nota.Application;

namespace Nota.App;

internal static class ModularTimelineWiring
{
    public static void Attach(ModularView.TimelineDock dock, ArrangementView arrangement, ISettingsService settings, AutomationUi? automation)
    {
        dock.Attach(arrangement.CreateModularTimeline(), settings.Current.ModularTimelineShown, settings.Current.ModularTimelineHeight, (shown, height) =>
        {
            (settings.Current.ModularTimelineShown, settings.Current.ModularTimelineHeight) = (shown, height);
            settings.Save();
        });
        if (automation is null) return;
        automation.ShowNearby = dock.ShowAutomation;
        automation.ExtendMenu = dock.AddModulateItems;
        dock.AutomationItems = automation.Items;
    }
}
