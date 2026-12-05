using System.Collections.Generic;
using FairyGUI;
using UnityEngine;

/// <summary>Pop-up status exhibits. The cast uses the existing handbook troop silhouettes.</summary>
internal sealed class BookStatusMotion : BookPaperMotion
{
    readonly struct Scene
    {
        public readonly string troop;
        public readonly Card setting, effect;
        public Scene(string troop, Card setting, Card effect)
        {
            this.troop = troop;
            this.setting = setting;
            this.effect = effect;
        }
    }

    // The first piece folds up with the scenery. The second is a foreground pull-tab.
    static Card Stand(string art, int x, int foot, int w, int h, int turn = 0) =>
        new Card(art,x,foot,w,h,Motion.Fan,0,0,turn);
    static Card Tab(string art, int x, int foot, int w, int h, Motion motion, int travel, int turn = 0, bool mirror = false) =>
        new Card(art,x,foot,w,h,motion,22,travel,turn,mirror);

    static readonly Dictionary<string, Scene> scenes = new Dictionary<string, Scene>
    {
        { "status.ColdDebuff", new Scene("bks002", // Miner rat
            Stand("stFrost",174,454,165,107,25), Tab("iceChip",399,467,108,150,Motion.Lift,72,-13)) },
        { "status.TraumaDebuff", new Scene("bks029", // Cat Knight
            Stand("Bandage",166,454,99,95,-16), Tab("Gashes",377,387,99,106,Motion.Slide,32,-15)) },
        { "status.CourageBuff", new Scene("bks032", // General Cat
            Stand("pt012",175,448,124,180,30), Tab("Buckler",406,419,99,110,Motion.Fan,0,-34)) },
        { "status.ResoluteBuff", new Scene("bks031", // Iron Wall Guard
            Stand("pt017",181,462,137,83), Tab("msArrow",424,383,99,35,Motion.Slide,77,12,mirror:true)) },
        { "status.SuckBloodBuff", new Scene("bks043", // Dark cat
            Stand("bks002",463,453,111,151), Tab("Drop",354,372,65,78,Motion.Slide,81,-15)) },
        { "status.GiantBuff", new Scene("bks014", // Huge monster
            Stand("brick",159,463,112,48), Tab("bks002",449,462,66,78,Motion.Fold,0)) },
        { "status.FalseLifeBuff", new Scene("bks051", // Eternal follow
            Stand("ewCrownSeal",302,469,300,74), Tab("Drop",414,427,64,80,Motion.Descend,0,7)) },
        { "status.AngerBuff", new Scene("bks033", // Cat dad
            Stand("ewFlame",175,447,115,138,-18), Tab("Gashes",409,416,70,85,Motion.Turn,21,32)) },
        { "status.ArmorBuff", new Scene("bks020", // Fortress
            Stand("pt016",176,458,129,134), Tab("Buckler",384,438,101,112,Motion.Fan,0,-53)) },
        { "status.AttackHealBuff", new Scene("bks035", // Championship
            Stand("msTarget",439,452,103,145), Tab("Mend",240,360,64,74,Motion.Lift,49)) },
        { "status.ConcentratedBuff", new Scene("bks018", // Boulder
            Stand("pt017",179,454,141,110), Tab("msTarget",430,459,104,143,Motion.Fold,0)) },
        { "status.RageBuff", new Scene("bks009", // Board friend
            Stand("ewWind",171,450,153,64), Tab("msCard",445,378,74,71,Motion.Slide,-87,42)) },
        { "status.FearDebuff", new Scene("bks027", // Cat son
            Stand("foSpectre",435,441,149,181,14), Tab("stTrail",200,460,141,52,Motion.Slide,59)) },
        { "status.BlindDebuff", new Scene("bks006", // Harm eyebrow
            Stand("msTarget",439,457,108,149), Tab("Blindfold",249,333,77,73,Motion.Turn,18,-23)) },
        { "status.PreciseBuff", new Scene("bks005", // Shenji
            Stand("msTarget",437,448,106,147), Tab("msArrow",409,359,122,47,Motion.Slide,-117)) },
        { "status.CrystallizationDebuff", new Scene("bks023", // Y-3
            Stand("spWingLeft",172,454,145,164), Tab("spWingRight",395,462,132,138,Motion.Lift,56,-11)) },
        { "status.FalsePowerBuff", new Scene("bks013", // Invincible
            Stand("ewWind",179,456,135,56), Tab("bks003",448,458,111,136,Motion.Slide,-84,-18)) },
        { "status.PhantomNightmareBuff", new Scene("bks042", // Hungry
            Stand("ewVortex",313,460,311,66), Tab("Drop",367,353,70,82,Motion.Slide,79,26)) },
        { "status.HeavyWoundDebuff", new Scene("bks010", // Miner head
            Stand("Bandage",170,454,120,96,-23), Tab("MendBlocked",409,405,89,98,Motion.Descend,11)) },
        { "status.ThunderstormParalysisDebuff", new Scene("bks046", // Thunderstorm cat
            Stand("pt036",175,451,122,116), Tab("nail",415,430,62,133,Motion.Descend,0,-9)) },
        { "status.TransientAshBuff", new Scene("bks039", // Flame cat
            Stand("ewFlame",168,455,112,155,24), Tab("Mend",394,366,78,89,Motion.Lift,61)) },
        { "status.DecadentDebuff", new Scene("bks004", // Miaosuan
            Stand("pt004",160,456,112,124), Tab("msArrow",426,462,86,32,Motion.Descend,-20,36)) },
        { "status.ParalysisDebuff", new Scene("bks037", // Fork apprentice
            Stand("ewCoil",166,458,111,120), Tab("Stars",322,274,104,74,Motion.Turn,16,37)) },
        { "status.StickyDebuff", new Scene("bks001", // Scavenger
            Stand("pt038",173,454,115,128), Tab("vine",319,470,199,67,Motion.Bloom,7)) },
    };

    static readonly string[] marks = { "Drop", "Gashes", "Mend", "MendBlocked", "Buckler", "Bandage", "Blindfold", "Stars" };
    static readonly NTexture[] marksCache = new NTexture[8];
    static NTexture marksSheet;
    string status;

    public BookStatusMotion(GLoader actor) : base(actor, actor.parent.GetChild("Booth").asLoader)
    {
        // Use the grimoire's stone platform under the figures, in the authored booth's display slot.
        actor.parent.GetChild("Booth").asLoader.url = "ui://cgpanl01spFloor";
        actor.parent.SetChildIndex(right, actor.parent.GetChildIndex(actor));
    }

    internal static NTexture Cast(string id) =>
        id != null && scenes.TryGetValue(id, out var scene) ? Art(scene.troop) : null;

    protected override NTexture SceneryArt(string key)
    {
        int i = System.Array.IndexOf(marks,key);
        if (i < 0) return Art(key);
        if (marksCache[i] != null) return marksCache[i];
        if (marksSheet == null)
        {
            var tex = Resources.Load<Texture2D>("FairyGUI/BookCards/StatusPaperMarks");
            if (tex == null) return null;
            marksSheet = new NTexture(tex) { destroyMethod = DestroyMethod.None };
        }
        return marksCache[i] = new NTexture(marksSheet,new Rect(i % 4 * 64,i / 4 * 64,64,64),false);
    }

    protected override void Arrange(string id)
    {
        status = id;
        if (scenes.TryGetValue(id, out var scene))
        {
            back = scene.setting;
            accent = scene.effect;
        }
        else
        {
            back = Stand("ctSpellbook",172,450,110,92);
            accent = Tab("star",425,395,55,62,Motion.Lift,43);
        }
        subject = Figure(Motion.Lift,66,x:304,foot:466,w:238,h:230);
    }

    static float Ramp(float frame, float start, float span) =>
        Mathf.SmoothStep(0,1,Mathf.Clamp01((frame-start)/span));
    static float Beat(float frame,float start,float span)
    {
        float phase = Mathf.Clamp01((frame-start)/span);
        return 4 * phase * (1-phase);
    }

    protected override void React(float frame)
    {
        float response = Ramp(frame,22,20);
        float first = Beat(frame,21,11);
        float second = Beat(frame,34,12);
        float shift = 0, lean = 0, scale = 1, tint = 0;
        Color color = Color.white;
        switch (status)
        {
            case "status.ColdDebuff":
                shift = 15*first - 5*second; lean = -4*first + 2*second;
                color = new Color(.66f,.84f,1); tint = response; break;
            case "status.TraumaDebuff":
                lean = -9*first - 13*second; shift = -6*first - 10*second;
                color = new Color(1,.51f,.43f); tint = first + second;
                right.alpha *= 1 - .6f * Beat(frame,32,7); break;
            case "status.CourageBuff": shift = 10*response; lean = 5*first; break;
            case "status.ResoluteBuff": right.x += 20*second; right.rotation += 26*second; break;
            case "status.SuckBloodBuff":
                left.rotation -= 10*first; shift = 12*first; right.y -= 19*second;
                color = new Color(1,.64f,.62f); tint = second; break;
            case "status.GiantBuff": scale = .72f + .54f*response + .035f*second; break;
            case "status.FalseLifeBuff":
                actor.alpha *= 1-.7f*first-.19f*second; actor.y += 18*first; right.y += 38*response; break;
            case "status.AngerBuff": shift = 25*first - 11*second; lean = 12*first - 9*second;
                color = new Color(1,.65f,.49f); tint = response; break;
            case "status.ArmorBuff": right.x -= 12*first; lean = -2*second; break;
            case "status.AttackHealBuff": shift = 26*first; lean = 11*first;
                color = new Color(.68f,1,.72f); tint = second; break;
            case "status.ConcentratedBuff": scale = 1-.35f*response; shift = 24*second;
                right.rotation += 15*second; break;
            case "status.RageBuff": shift = 21*first+34*second; lean = 10*(first+second); break;
            case "status.FearDebuff": shift = -54*response; lean = -11*first-5*second; break;
            case "status.BlindDebuff": lean = 13*first-6*second; right.y += 10*response; break;
            case "status.PreciseBuff": lean = 5*(first+second); left.rotation += 8*(first+second);
                right.x -= 50*Beat(frame,33,8); break;
            case "status.CrystallizationDebuff": color = new Color(.77f,.69f,1); tint = response;
                scale = 1-.045f*response; break;
            case "status.FalsePowerBuff": shift = 24*first; lean = 10*first;
                right.x += 17*response; right.rotation += 12*second; break;
            case "status.PhantomNightmareBuff": right.y -= 34*second; actor.alpha *= 1-.34f*first;
                color = new Color(.88f,.63f,1); tint = response; break;
            case "status.HeavyWoundDebuff": shift = -41*response; lean = -15*first-6*response; break;
            case "status.ThunderstormParalysisDebuff": lean = -6*first+4*second;
                color = new Color(.69f,.78f,.94f); tint = response; break;
            case "status.TransientAshBuff": scale = 1+.12f*response;
                color = new Color(1,.76f,.56f); tint = second; break;
            case "status.DecadentDebuff": lean = 8*response; actor.y += 6*response;
                color = new Color(.72f,.71f,.66f); tint = response; break;
            case "status.ParalysisDebuff": shift = 4*first-4*second; right.rotation += 9*second; break;
            case "status.StickyDebuff": shift = 19*first+7*second; lean = 8*first+3*second;
                right.scaleX *= 1+.16f*first; break;
        }
        actor.x += shift;
        actor.rotation += lean;
        actor.SetScale(actor.scaleX*scale,actor.scaleY*scale);
        actor.color = Color.Lerp(Color.white,color,tint);
    }
}

