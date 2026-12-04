using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Filtering;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace Tape0317.Interaction
{
    /// <summary>
    /// Filtro para el socket del reproductor: SOLO acepta cosas que se agarran (la cinta).
    /// Sin esto el socket "marcaba" y se tomaba la perilla, porque la perilla también es interactuable.
    /// Va en el mismo objeto que el XRSocketInteractor (SimpleSocket). Lo agrega TAPE → 3 Muebles.
    /// </summary>
    [RequireComponent(typeof(XRSocketInteractor))]
    public class SocketSoloCinta : MonoBehaviour, IXRHoverFilter, IXRSelectFilter
    {
        XRSocketInteractor socket;

        public bool canProcess => isActiveAndEnabled;

        void Awake() => socket = GetComponent<XRSocketInteractor>();

        void OnEnable()
        {
            socket.hoverFilters.Add(this);
            socket.selectFilters.Add(this);
        }

        void OnDisable()
        {
            socket.hoverFilters.Remove(this);
            socket.selectFilters.Remove(this);
        }

        // Solo objetos agarrables (XRGrabInteractable): la cinta sí; la perilla y el botón no.
        public bool Process(IXRHoverInteractor interactor, IXRHoverInteractable interactable) => interactable is XRGrabInteractable;
        public bool Process(IXRSelectInteractor interactor, IXRSelectInteractable interactable) => interactable is XRGrabInteractable;
    }
}
