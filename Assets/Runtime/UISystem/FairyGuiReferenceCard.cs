using System;
using FairyGUI;
using UnityEngine;

/// <summary>The editor preview and both handbook entry points bind the same published template.</summary>
public sealed class FairyGuiReferenceCard : GComponent
{
    readonly GComponent content;

    public FairyGuiReferenceCard()
    {
        content = UIPackage.CreateObject("MenuPanels", "BookReferenceDetail").asCom;
        SetSize(content.width, content.height);
        AddChild(content);
    }

    public void Bind(BookEntry entry, Func<Sprite, NTexture> texture, Sprite portrait)
    {
        BindAuthored(content, entry, texture(portrait));
    }

    public static void BindAuthored(GComponent view, BookEntry entry, NTexture portrait)
    {
        view.GetController("Kind").selectedPage = entry.cardKind.ToString();
        view.GetChild("Portrait").asLoader.texture = portrait;
        view.GetChild("Name").text = entry.displayName;
        view.GetChild("UpperHeading").text = entry.UpperHeading;
        view.GetChild("LowerHeading").text = entry.LowerHeading;
        view.GetChild("Upper").text = entry.detailText;
        view.GetChild("Lower").text = entry.explainText;
    }
}
