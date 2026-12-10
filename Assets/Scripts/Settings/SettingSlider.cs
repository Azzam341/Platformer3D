using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>A slider row whose left / right steps are a chosen size (the stock slider steps by a tenth or by 1).</summary>
public class SettingSlider : Slider
{
    public float step = 1f;
    public TextMeshProUGUI valueLabel;
    public Func<float, string> format;

    public override void OnMove(AxisEventData e)
    {
        if (e.moveDir == MoveDirection.Left) { value = Mathf.Clamp(value - step, minValue, maxValue); e.Use(); }
        else if (e.moveDir == MoveDirection.Right) { value = Mathf.Clamp(value + step, minValue, maxValue); e.Use(); }
        else base.OnMove(e);
    }

    public void ShowValue()
    {
        if (valueLabel != null) valueLabel.text = format != null ? format(value) : value.ToString("0");
    }
}
