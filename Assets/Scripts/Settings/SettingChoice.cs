using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// A settings row that picks one of a list of values: ◀ value ▶. Left / right (keyboard, D-pad, stick) step through
/// the values, Submit steps forward, and the arrows can be clicked or tapped. The whole row is the selectable, so the
/// row's background shows the selection.
/// </summary>
public class SettingChoice : Selectable, ISubmitHandler
{
    public string[] options = Array.Empty<string>();
    public TextMeshProUGUI valueLabel;
    /// <summary>Wraps from the last value to the first (on/off switches); ordered lists stop at the ends.</summary>
    public bool wrap;
    public Action<int> changed;
    public int Index { get; private set; }

    public void SetIndex(int i, bool notify)
    {
        if (options.Length == 0) return;
        Index = Mathf.Clamp(i, 0, options.Length - 1);
        if (valueLabel != null) valueLabel.text = options[Index];
        if (notify) changed?.Invoke(Index);
    }

    public void Step(int dir)
    {
        if (options.Length == 0) return;
        int next = Index + dir;
        if (wrap) next = (next + options.Length) % options.Length;
        else next = Mathf.Clamp(next, 0, options.Length - 1);
        if (next != Index) SetIndex(next, true);
    }

    public override void OnMove(AxisEventData e)
    {
        if (e.moveDir == MoveDirection.Left) { Step(-1); e.Use(); }
        else if (e.moveDir == MoveDirection.Right) { Step(1); e.Use(); }
        else base.OnMove(e);
    }

    public void OnSubmit(BaseEventData e) => Step(1);
}
