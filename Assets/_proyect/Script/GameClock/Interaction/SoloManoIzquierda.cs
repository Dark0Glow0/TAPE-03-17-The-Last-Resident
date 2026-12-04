using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Filtering;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace Tape0317.Interaction
{
    /// <summary>
    /// La cámara VHS se agarra SOLO con la mano izquierda (el modelo está hecho para esa mano:
    /// la correa va a la izquierda y la pantallita abierta queda hacia la derecha, mirándote).
    /// La mano derecha ni la "marca" ni la toma.
    /// Va en el mismo objeto que el XRGrabInteractable (CamaraVHS / CamaraVHS_present). Lo agrega TAPE → 9.
    /// </summary>
    [RequireComponent(typeof(XRBaseInteractable))]
    public class SoloManoIzquierda : MonoBehaviour, IXRHoverFilter, IXRSelectFilter
    {
        [Tooltip("Dejar agarrar con interactores sin mano definida (simulador, teclado de prueba). " +
                 "Apágalo si ves que la mano derecha igual la toma.")]
        [SerializeField] bool permitirSinMano = true;

        XRBaseInteractable interactable;

        public bool canProcess => isActiveAndEnabled;

        void Awake() => interactable = GetComponent<XRBaseInteractable>();

        void OnEnable()
        {
            interactable.hoverFilters.Add(this);
            interactable.selectFilters.Add(this);
        }

        void OnDisable()
        {
            interactable.hoverFilters.Remove(this);
            interactable.selectFilters.Remove(this);
        }

        public bool Process(IXRHoverInteractor interactor, IXRHoverInteractable target) => Permitido(interactor);
        public bool Process(IXRSelectInteractor interactor, IXRSelectInteractable target) => Permitido(interactor);

        bool Permitido(IXRInteractor interactor)
        {
            // Un socket (si algún día la dejas en uno) siempre puede.
            if (interactor is XRSocketInteractor) return true;
            switch (interactor.handedness)
            {
                case InteractorHandedness.Left: return true;
                case InteractorHandedness.None: return permitirSinMano;
                default: return false;   // derecha
            }
        }
    }
}
