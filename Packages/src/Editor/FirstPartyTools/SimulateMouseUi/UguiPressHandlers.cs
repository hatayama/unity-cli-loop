#nullable enable
using UnityEngine;
using UnityEngine.EventSystems;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// The objects that take the pointer-down and the click of one press. They differ when a child, such as a ripple
    /// effect on a Button, takes only the pointer-down.
    /// </summary>
    internal readonly struct UguiPressHandlers
    {
        internal UguiPressHandlers(GameObject? down, GameObject? click)
        {
            Down = down;
            Click = click;
        }

        // Dispatching an event reaches only the exact target, so composite controls need this hierarchy traversal.
        internal static UguiPressHandlers Find(GameObject rawTarget)
        {
            return new UguiPressHandlers(
                ExecuteEvents.GetEventHandler<IPointerDownHandler>(rawTarget),
                ExecuteEvents.GetEventHandler<IPointerClickHandler>(rawTarget));
        }

        internal GameObject? Down { get; }
        internal GameObject? Click { get; }

        // The one a response names. Null when nothing takes the press.
        internal GameObject? Named => Down != null ? Down : Click;

        // A long press sends no click.
        internal UguiPressHandlers WithoutClick()
        {
            return new UguiPressHandlers(Down, null);
        }
    }
}
