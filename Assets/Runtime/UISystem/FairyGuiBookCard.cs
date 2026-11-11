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
        var roleArt=Find(card,"Role");
        if(roleArt!=null)Overlay(card,roleArt,"LiveRole",role,texture);
        var star=card.GetChild("123")??FindSuffix(card,"23");
        if(star!=null){Sprite icon=data.bookStarIcons.Length>=entry.star&&entry.star>0?data.bookStarIcons[entry.star-1]:null;Overlay(card,star,"LiveStar",icon,texture);}
        var race=FindSuffix(card,"24");
        if(race!=null){Sprite icon=null;foreach(var item in data.bookRaceIcons)if(item.id==entry.raceId){icon=item.sprite;break;}Overlay(card,race,"LiveRace",icon,texture);}
    }
    static GObject Find(GComponent card,string prefix){foreach(var child in card.GetChildren())if(child.name.StartsWith(prefix,StringComparison.Ordinal)&&child is GImage)return child;return null;}
    static GObject FindSuffix(GComponent card,string suffix){foreach(var child in card.GetChildren())if(child is GImage&&child.name.EndsWith(suffix,StringComparison.Ordinal))return child;return null;}
    static void Overlay(GComponent card,GObject original,string name,Sprite sprite,Func<Sprite,NTexture> texture)
    {
        original.visible=false;var loader=card.GetChild(name)?.asLoader;
        if(loader==null){loader=new GLoader{name=name,touchable=false,fill=FillType.Scale,align=AlignType.Center,verticalAlign=VertAlignType.Middle};card.AddChild(loader);}
        loader.SetXY(original.x,original.y);loader.SetSize(original.width,original.height);loader.texture=sprite==null?null:texture(sprite);
    }
}
