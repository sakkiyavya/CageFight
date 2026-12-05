using System;
using FairyGUI;
using UnityEngine;

/// <summary>One data contract shared by the live menu and the book authoring preview.</summary>
public static class FairyGuiBookCard
{
    static readonly string[] Fields={"Text__TMP_22","Text__TMP_8","Text__TMP_10","Text__TMP_12","Text__TMP_14","Text__TMP_16","Text__TMP_18","Text__TMP_6"};
    public static void Bind(GComponent card,BookEntry entry,FairyGuiMenuData data,Func<Sprite,NTexture> texture,Sprite role)
    {
        string[] values={entry.displayName,entry.repelText,entry.quantityText,entry.scopeText,entry.timeText,entry.weightText,entry.coinText,entry.explainText};
        for(int i=0;i<Fields.Length;i++)if(card.GetChild(Fields[i]) is GTextField text)text.text=values[i]??"";
        card.GetChild("LiveRole").asLoader.texture = texture(role);
        Sprite star = entry.star > 0 && entry.star <= data.bookStarIcons.Length ? data.bookStarIcons[entry.star-1] : null;
        card.GetChild("LiveStar").asLoader.texture = texture(star);
        Sprite race = null;
        foreach (var item in data.bookRaceIcons)
            if (item.id == entry.raceId) { race = item.sprite; break; }
        card.GetChild("LiveRace").asLoader.texture = texture(race);
    }
}
