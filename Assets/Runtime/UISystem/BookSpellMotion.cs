using FairyGUI;

internal sealed class BookSpellExhibit
{
    internal const string MineralId = "spell.magic_energy_sing";
    readonly GComponent stage;
    readonly GLoader actor;
    readonly Controller performer;
    readonly Transition raiseStage;
    readonly BookSpellMotion motion;
    readonly Transition unfoldMineral;
    string spellId;
    bool played;

    internal BookSpellExhibit(GComponent stage)
    {
        this.stage = stage;
        actor = stage.GetChild("Actor").asLoader;
        performer = stage.GetController("Performer");
        raiseStage = stage.GetTransition("RaiseStage");
        FairyGuiBookArt.Apply(stage.GetChild("Floor"), "Floor");
        motion = new BookSpellMotion(actor);
        unfoldMineral = stage.GetTransition("UnfoldMineral");
        stage.onClick.Add(Replay);
        stage.onRemovedFromStage.Add(Stop);
    }

    internal static NTexture PublishedArt(string entryId, bool portrait = false) =>
        entryId == MineralId
            ? UIPackage.GetItemAssetByURL(portrait ? "ui://cgpanl01spOreChunk" : "ui://cgpanl01spOrePile") as NTexture
            : null;

    internal void Show(string id, NTexture subject)
    {
        if (spellId != id || actor.texture != subject)
        {
            Stop();
            spellId = id;
            actor.texture = subject;
        }
        performer.selectedPage = id == null ? "Empty" : id == MineralId ? "Mineral" : "Unit";
        if (!played) Replay();
    }

    internal void Replay()
    {
        if (spellId == null || !stage.visible || !stage.onStage) return;
        Stop();
        played = true;
        if (spellId == MineralId)
        {
            raiseStage.Play();
            unfoldMineral.Play(1, 0, null);
        }
        else motion.Play(spellId);
    }

    internal void Stop()
    {
        if (!played) return;
        played = false;
        if (!stage.isDisposed)
        {
            raiseStage.Stop(true, false);
            unfoldMineral.Stop(true, false);
        }
        motion.Stop();
    }
}

internal sealed class BookSpellMotion : BookPaperMotion
{
    public BookSpellMotion(GLoader actor) : base(actor, actor.parent.GetChild("Floor").asLoader) { }

    protected override bool Floats(string id) => id == "spell.dark_drain" || id == "spell.healing_circle" || id == "spell.Limitless Current";

    protected override void Arrange(string id)
    {
        switch (id)
        {
            case "spell.huge_cheese_magic":
                back = new Card("wheat",171,450,129,155,Motion.Fan,0,0,18);
                accent = new Card("wheat",457,447,108,133,Motion.Fan,8,0,-17,true);
                subject = Figure(Motion.Bloom,22,w:248,h:223); break;
            case "spell.hundred_years_ice":
                back = new Card("stFrost",169,456,166,104,Motion.Fan,0,0,32,true);
                accent = new Card("iceChip",443,441,86,166,Motion.Lift,22,72,-14);
                subject = Figure(Motion.Lift,82,w:209,h:255); break;
            case "spell.last_minecart":
                back = new Card("rails",303,470,340,49,Motion.Fold,0);
                accent = new Card("crystal",461,436,67,83,Motion.Turn,22,0,-32);
                subject = Figure(Motion.Slide,-127,5,x:294,foot:450,w:237,h:194); break;
            case "spell.meteor_fall":
                back = new Card("crater",316,469,300,100,Motion.Fold,0);
                accent = new Card("oreChip",451,412,50,60,Motion.Lift,25,53,23);
                subject = Figure(Motion.Descend,-86,-18,x:287,foot:413,w:203,h:215); break;
            case "spell.brick_slam":
                back = new Card("brick",252,459,162,58,Motion.Slide,0,-66);
                accent = new Card("brick",395,460,124,53,Motion.Slide,3,63);
                subject = Figure(Motion.Descend,0,9,foot:413,w:223,h:197); break;
            case "spell.Unstable ore Magic":
                back = new Card("oreChip",179,450,90,87,Motion.Fan,0,0,33);
                accent = new Card("oreChip",444,400,61,71,Motion.Lift,25,54,-30,true);
                subject = Figure(Motion.Turn,22,-28,w:227,h:229); break;
            case "spell.strange_mine_magic":
                back = new Card("fang",187,449,85,132,Motion.Fan,0,0,52);
                accent = new Card("fang",433,441,72,101,Motion.Fan,22,0,-47,true);
                subject = Figure(Motion.Fold,0,w:229,h:216); break;
            case "spell.dancing_statue_magic":
                back = new Card("windingKey",175,440,76,88,Motion.Turn,0,0,-72);
                accent = new Card("fork",441,424,78,133,Motion.Fan,22,0,22);
                subject = Figure(Motion.Turn,4,-25,w:202,h:245); break;
            case "spell.shield_spell":
                back = new Card("msArrow",130,365,102,45,Motion.Slide,22,-58);
                accent = new Card("ewCrownSeal",321,464,250,67,Motion.Fold,0);
                subject = Figure(Motion.Fan,0,65,x:316,w:225,h:237); break;
            case "spell.crowbar":
                back = new Card("msStone",285,461,115,78,Motion.Fold,0);
                accent = new Card("hook",434,416,73,83,Motion.Turn,22,8,39);
                subject = Figure(Motion.Turn,0,64,x:290,foot:439,w:243,h:230); break;
            case "spell.Broom cat magic":
                back = new Card("ewWind",255,452,250,70,Motion.Slide,0,-80);
                accent = new Card("ewLeaf",440,366,82,84,Motion.Slide,25,-68,-38);
                subject = Figure(Motion.Slide,-86,-24,x:304,foot:424); break;
            case "spell.healing_circle":
                back = new Card("ewCrownSeal",309,467,290,74,Motion.Bloom,0,0);
                accent = new Card("ewLeaf",419,418,76,78,Motion.Fan,22,0,-27);
                subject = Figure(Motion.Lift,52,foot:411,w:210,h:192); break;
            case "spell.entangling_roots":
                back = new Card("branch",206,460,205,61,Motion.Slide,0,75);
                accent = new Card("vine",415,446,150,93,Motion.Fan,22,0,-46);
                subject = Figure(Motion.Bloom,15,x:299,foot:435,w:230,h:203); break;
            case "spell.fireball":
                back = new Card("ewCrownSeal",306,462,320,85,Motion.Turn,0,0,-19);
                accent = new Card("ewVortex",303,342,192,90,Motion.Bloom,14,0,8);
                subject = Figure(Motion.Descend,-61,-19,x:302,foot:419,w:219,h:230); break;
            case "spell.chain_lightning":
                back = new Card("ewBolt",163,439,88,98,Motion.Bloom,0,12);
                accent = new Card("ewBolt",458,351,65,71,Motion.Bloom,25,20);
                subject = Figure(Motion.Slide,-70,14,x:314,foot:418,w:250,h:179); break;
            case "spell.thunder_lance":
                back = new Card("scorch",317,462,243,65,Motion.Fold,0);
                accent = new Card("ewBolt",348,287,74,75,Motion.Bloom,22,18);
                subject = Figure(Motion.Descend,0,0,foot:446,w:140,h:233); break;
            case "spell.Limitless Current":
                back = new Card("ewCoil",192,456,93,116,Motion.Turn,0,0,-23);
                accent = new Card("nail",439,408,51,105,Motion.Lift,25,68,12);
                subject = Figure(Motion.Bloom,40,foot:432,w:234,h:215); break;
            case "spell.Bababoyi magic":
                back = new Card("ewVortex",311,466,304,87,Motion.Turn,0,0,-26);
                accent = new Card("coilChip",443,379,78,69,Motion.Slide,25,47,45);
                subject = Figure(Motion.Turn,67,-48,foot:437,w:210,h:229); break;
            case "spell.Omniscient magic":
                back = new Card("ewCrownSeal",308,463,295,80,Motion.Fold,0);
                accent = new Card("ewFlame",438,423,82,112,Motion.Lift,22,54);
                subject = Figure(Motion.Fan,0,-37,foot:434,w:218,h:219); break;
            case "spell.Kende magic":
                back = new Card("star",191,415,71,75,Motion.Turn,22,18,-66);
                accent = new Card("ewCrownSeal",317,465,283,80,Motion.Bloom,0,0);
                subject = Figure(Motion.Turn,44,95,foot:421,w:212,h:216); break;
            case "spell.whale_fall":
                back = new Card("tide",175,461,162,148,Motion.Fan,0,0,32);
                accent = new Card("fin",451,439,110,83,Motion.Fan,22,0,-37);
                subject = Figure(Motion.Lift,77,-27,x:283,foot:435,w:253,h:202); break;
            case "spell.dark_drain":
                back = new Card("ewVortex",309,466,285,76,Motion.Fold,0);
                accent = new Card("spShard",424,380,57,82,Motion.Slide,25,69,-32);
                subject = Figure(Motion.Bloom,-27,foot:427,w:212,h:220); break;
            default:
                back = new Card("spWingLeft",166,453,140,133,Motion.Fold,0);
                accent = new Card("spShard",437,397,62,83,Motion.Lift,25,65);
                subject = Figure(Motion.Lift,70); break;
        }
    }

}
