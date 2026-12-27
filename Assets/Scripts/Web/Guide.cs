using System.Linq;
using UnityEngine;
using UnityEngine.UI;

/// The first few things there are to do, one short label at a time, where they're done. Each goes for good once it has been.
public class Guide : MonoBehaviour
{
    /// Which have been learnt, a bit for each. Kept in the save.
    public static int Learnt;

    const int Tickets = 1, Clean = 2, Train = 4, Staff = 8;

    Tip tip;
    UIController ui;
    BuildController build;
    ObjectBuildable machine;
    float look;
    int machines, trains;
    bool hasStaff, canBuyTrain;
    Litter litter;

    public void Begin(UIController owner, BuildController controller)
    {
        ui = owner; build = controller;
        tip = Tip.Make((RectTransform)owner.transform, true);
        machine = Resources.Load<ObjectBuildable>("BuildItems/TicketMachine");
        Litter.CleanedByHand += OnCleaned;
    }

    void OnDestroy() => Litter.CleanedByHand -= OnCleaned;
    void OnCleaned() => Learn(Clean);
    static bool Knows(int what) => (Learnt & what) != 0;
    static void Learn(int what) { if (Knows(what)) return; Learnt |= what; SaveManager.Changed(); }

    void LateUpdate()
    {
        if (!SaveManager.IsStationReady || Web.Waiting || Web.Opening > 0 || UIController.IsUiHidden) { tip.Hide(); return; }
        if (Learnt == (Tickets | Clean | Train | Staff)) { tip.Hide(); return; }
        if (Time.unscaledTime > look) { look = Time.unscaledTime + .3f; Look(); }

        bool panel = UIController.IsCameraInputBlockedByMenu || ui.buildPanel.activeSelf, building = build.IsAnyBuildModeActive;
        if (!Knows(Tickets) && ShowTickets(panel)) return;
        if (!panel && !building)
        {
            if (!Knows(Clean) && litter && !litter.IsPrompting && ShowAt("Hold to clean", litter.transform.position + Vector3.up * .5f, 14)) return;
            if (Knows(Tickets) && !Knows(Train) && canBuyTrain && ui.trainMenuButton.gameObject.activeInHierarchy) { At("Buy another train", ui.trainMenuButton); return; }
            if (Knows(Tickets) && !Knows(Staff) && ui.staffMenuButton.gameObject.activeInHierarchy) { At("Hire a janitor", ui.staffMenuButton); return; }
        }
        tip.Hide();
    }

    void At(string say, Button b)
    {
        // Under the button's name where it has one, unless the row is at the bottom and the label goes over it.
        var word = b.transform.Find("Word") as RectTransform;
        tip.Show(say, word && word.gameObject.activeSelf && word.position.y > Screen.height / 2 ? word : (RectTransform)b.transform);
    }

    bool ShowAt(string say, Vector3 place, float room)
    {
        var at = Camera.main.WorldToScreenPoint(place);
        if (at.x < 30 || at.x > Screen.width - 30 || at.y < 30 || at.y > Screen.height * .86f) return false;
        tip.Show(say, at, room);
        return true;
    }

    /// The opening station has one ticket machine, which isn't enough. Where to press, which one, and where it goes.
    bool ShowTickets(bool panel)
    {
        if (ui.buildPanel.activeSelf)
        {
            if (build.isBuildingMode && build.PlacingName == machine.objectName) return ShowSpot();
            var item = ui.buildPanel.GetComponent<BuildMenuController>().ButtonFor(machine);
            if (!item) return false;
            if (Web.Touch) tip.Ring(item); else tip.Show(machine.objectName, item);
            return true;
        }
        if (build.isBuildingMode) return build.PlacingName == machine.objectName && ShowSpot();
        if (panel || build.IsAnyBuildModeActive || !ui.buildMenuButton.gameObject.activeInHierarchy) return false;
        At("Add a ticket machine", ui.buildMenuButton);
        return true;
    }

    /// Beside the machine that's already there.
    bool ShowSpot()
    {
        var there = FindObjectsByType<TicketMachineController>(FindObjectsSortMode.None).FirstOrDefault(m => m.GetComponent<PlacedBuildable>());
        if (!there) return false;
        return ShowAt("Put it by this one", there.transform.position + Vector3.up * 5f, 6);
    }

    void Look()
    {
        machines = FindObjectsByType<TicketMachineController>(FindObjectsSortMode.None).Count(m => m.GetComponent<PlacedBuildable>());
        trains = TrainManager.Instance ? TrainManager.Instance.unlockedTrains.Count : 0;
        hasStaff = StaffManager.Instance && StaffManager.Instance.hiredStaff.Count > 0;
        if (machines >= 2) Learn(Tickets);
        if (trains >= 2) Learn(Train);
        if (hasStaff) { Learn(Staff); Learn(Clean); }
        canBuyTrain = EconomyManager.Instance && EconomyManager.Instance.money >= 750;
        if (!litter || !Knows(Clean)) litter = JanitorCoordinator.Instance ? JanitorCoordinator.Instance.allLitter.FirstOrDefault(l => l) : null;
    }
}
