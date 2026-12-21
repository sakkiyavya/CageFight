using FairyGUI;
using UnityEngine;

/// <summary>Derive the next action from the live battle, including cancelled drags and pooled buildings.</summary>
internal sealed class FirstBattleLesson
{
    enum Step { Free, Build, Drag, Camp, Train }
    readonly FairyGuiBattleHudLayout hud;
    readonly DoctorCue cue;
    Step step;
    BuildingTraining highlightedCamp;
    TroopTrainingSlot slot;
    float resumeScale, waitingSince, cheerUntil, incomeUntil;
    Vector3 site;
    Vector2Int footprint;
    bool siteFound, assisted, greeted, nudging;

    internal float FirstInterval(BuildingTraining source, float seconds)
    {
        if (assisted || step != Step.Train || TroopTrainingPanel.ActiveBuilding != source) return seconds;
        assisted = true;
        return Mathf.Min(seconds, 8f);
    }

    internal FirstBattleLesson(FairyGuiBattleHudLayout hud, DoctorCue cue)
    {
        this.hud = hud;
        this.cue = cue;
    }

    internal bool BlocksWorld(Vector2 screen) => step != Step.Free &&
        (step != Step.Camp || !cue.Target.Contains(DoctorCue.Point(screen)));
    internal bool IsCampTarget(BuildingTraining target) =>
        Paused && step == Step.Camp && cue.Locked && target && highlightedCamp == target;
    internal bool AllowsBuilding(int index) => step == Step.Free || (step == Step.Drag && index == 0);
    internal bool AllowsSlot(TroopTrainingSlot target) => step == Step.Free || (step == Step.Train && target == slot);
    internal bool Paused => resumeScale > 0;

    internal void Release()
    {
        step = Step.Free;
        highlightedCamp = null;
        slot = null;
        if (Paused && Time.timeScale == 0) Time.timeScale = resumeScale;
        resumeScale = 0;
    }

    void Require(Step next, string line, Rect target, Rect drop = default, bool dragging = false)
    {
        if (step != next)
        {
            waitingSince = Time.unscaledTime;
            nudging = false;
        }
        if (next == Step.Camp && Time.unscaledTime - waitingSince > 9 &&
            !UserGlobalInfo.Instance.HasSeenHint(BattleHint.IdleCamp))
            nudging = true;
        if (nudging)
            line = "指挥官？兵营空着呢，点它安排工作！";
        cue.Show(line, target, true, drop, dragging);
        if (!cue.Locked) { Release(); return; }
        if (nudging) UserGlobalInfo.Instance.MarkHintSeen(BattleHint.IdleCamp);
        step = next;
        if (!Paused && Time.timeScale > 0)
        {
            resumeScale = Time.timeScale;
            Time.timeScale = 0;
        }
    }

    internal static Rect Building(Component building)
    {
        if (!building) return default;
        if (building.TryGetComponent(out BoxCollider2D hit) && hit.enabled)
            return DoctorCue.World(hit.bounds);
        var size = building.GetComponent<GameObjectProperty>()?.occupySpace ?? Vector2Int.one;
        return DoctorCue.World(new Bounds(building.transform.position,new Vector3(size.x,size.y,0)));
    }

    Rect SuggestedDrop(StageConfig config)
    {
        var grid = MapCells.Instance;
        if (!grid) return default;
        if (!siteFound)
        {
            footprint = hud.Camp.Footprint;
            if (footprint.x < 1 || footprint.y < 1) return default;
            var home = config.friendlyMainBaseGridPosition;
            int mid = (home.x + config.EnemyMainBaseGridPosition.x) / 2;
            for (int x = home.x+5; x+footprint.x < mid && !siteFound; x++)
            for (int d = 0; d < 9 && !siteFound; d++)
            {
                int y = home.y + (d%2 == 0 ? -d/2 : (d+1)/2);
                bool free = true;
                for (int i=0; i<footprint.x && free; i++)
                for (int j=0; j<footprint.y; j++)
                    if (!grid.IsInRange(x+i,y+j) || grid.GetOccupierCount(x+i,y+j) != 0) { free=false; break; }
                if (!free) continue;
                // Placement floors the pointer minus half the footprint. Aim half a cell inside.
                site = new Vector3(x+footprint.x*.5f+.5f,y+footprint.y*.5f+.5f);
                siteFound = FairyGuiViewport.RootSafe.Contains(DoctorCue.World(new Bounds(site,Vector3.one)).center);
            }
        }
        return siteFound ? DoctorCue.World(new Bounds(site, new Vector3(footprint.x,footprint.y))) : default;
    }

    internal bool Celebrating => Time.unscaledTime < cheerUntil;
    internal void DismissCelebration() => cheerUntil = 0;

    internal bool Tick(StageConfig stage, float age, UserGlobalInfo user, BuildingTraining camp, bool constructing,
        bool dragging, bool failed)
    {
        if (user.Learned(Lesson.FirstSquad))
        {
            Release();
            if (Time.unscaledTime >= cheerUntil) return false;
            cue.Show("实验品……啊不，我们的勇士出发了！\n兵营会继续出兵，剩下的交给你了。");
            return true;
        }
        if (camp && camp.IsTraining)
        {
            Release();
            if (camp.LastProductionTime >= 0)
            {
                user.Learn(Lesson.FirstSquad);
                cheerUntil = Time.unscaledTime + 4;
                cue.Show("实验品……啊不，我们的勇士出发了！\n兵营会继续出兵，剩下的交给你了。");
            }
            else
            {
                // The training action has already registered upkeep. Use the same live rates as the HUD.
                var coins = Coins.Instance;
                if (coins && !user.HasSeenHint(BattleHint.Income))
                {
                    incomeUntil = Time.time + 5f;
                    user.MarkHintSeen(BattleHint.Income);
                }
                if (coins && Time.time < incomeUntil)
                    cue.ShowIncome(coins, DoctorCue.Bounds(hud.HintRoot.GetChild("CoinPerSecond_27")));
                else cue.Show("头像转完一圈，第一队就出发！",Building(camp));
            }
            return true;
        }
        incomeUntil = 0;
        if (!camp && constructing)
        {
            Release();
            hud.FoldConstruction();
            cue.Show("施工中！盖好以后，还得给它选个兵种。");
            return true;
        }
        if (!camp && !dragging && !hud.Expanded && age < 4.65f)
        {
            Release();
            var home = StageObjectInstantiator.LastFriendlyMainBase;
            if (!greeted && AudioManager.Instance && ResourceManager.Instance)
            {
                greeted = true;
                var clip = ResourceManager.Instance.GetAudio("DabaDoctor talk1");
                var cam = AudioManager.Instance.MainCamera;
                if (clip && cam) AudioManager.Instance.PlayEffectClip(clip,32,cam.transform);
            }
            if (age < 2.3f)
                cue.Show("醒醒，指挥官！守好咱们的大本营。",home ? Building(home.transform) : default);
            else cue.Show($"守够 {stage.DefenseTime:0} 秒就赢了！\n能提前拆掉敌营也行。",DoctorCue.Bounds(hud.HintRoot.GetChild("BattleTimer")));
            return true;
        }
        if (BuildingUpgradeButton.Active || BuildingRemoveButton.Active || (hud.HasActiveTouch && !dragging))
        {
            Release();
            return false;
        }
        if (camp)
        {
            if (TroopTrainingPanel.ActiveBuilding && TroopTrainingPanel.Instance)
            {
                slot = TroopTrainingPanel.Instance.FirstAvailable();
                if (!slot) { Release(); return false; }
                string instruction = $"点「{DoctorCue.TroopName(slot.Troop)}」，兵营自动出兵。";
                if (!user.HasSeenHint(BattleHint.Income))
                    instruction += $"\n维护费每秒 {slot.Troop.Upkeep} 金币，只从收入里扣。";
                Require(Step.Train,instruction,DoctorCue.Slot(slot));
            }
            else
            {
                highlightedCamp = camp;
                Require(Step.Camp,"兵营建好了。点一下它，安排训练！",Building(camp));
            }
        }
        else
        {
            int price = hud.Camp.CurrentConstructionCost;
            if (price < 0 || !Coins.Instance || Coins.Instance.CurrentCoins < price)
            {
                Release();
                return false;
            }
            if (!hud.Expanded && !dragging)
                Require(Step.Build,"你总不能自己上吧？\n点右下角「建造」，先盖一座兵营。",DoctorCue.Bounds(hud.HintRoot.GetChild("BuildMain")));
            else
            {
                Rect drop = SuggestedDrop(stage);
                Require(Step.Drag,failed ? "红色的地方盖不了！\n拖到空地，兵营不发红再松手。" :
                    drop.width > 0 ? "按住普通兵营，拖到虚线处松手。" : "按住普通兵营，拖到空地松手。",
                    DoctorCue.Bounds(hud.HintRoot.GetChild("BuildingInput0")),drop,dragging);
                if (failed && !dragging && cue.Locked) user.MarkHintSeen(BattleHint.InvalidDrop);
            }
        }
        return true;
    }
}
