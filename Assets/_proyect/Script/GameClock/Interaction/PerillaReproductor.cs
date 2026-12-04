using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.Content.Interaction;   // XRPushButton (el botón original)

namespace Tape0317.Interaction
{
    /// <summary>
    /// La perilla "Perilla" del reproductor VHS funciona como BOTÓN (igual que el PushButton):
    /// la presionas con el dedo (poke) o la agarras (grip) -> se hunde, vuelve, y prende/apaga
    /// el reproductor (llama a VHSPlayer.PressPower). No gira.
    /// Lo agrega solo el menú TAPE → 3 Muebles; no hay que configurar nada a mano.
    /// </summary>
    [RequireComponent(typeof(XRSimpleInteractable))]
    public class PerillaReproductor : MonoBehaviour
    {
        [Tooltip("El reproductor (objeto 'VHS' con VHSPlayer). Si está vacío lo busca solo.")]
        [SerializeField] VHSPlayer player;

        [Tooltip("El PushButton original. La perilla dispara EXACTAMENTE lo mismo que él (su 'On Press'): " +
                 "prender el reproductor + apagar la estática de la tele, etc. Si está vacío lo busca solo.")]
        [SerializeField] XRPushButton botonOriginal;

        [Tooltip("Hacia afuera del frente del reproductor (MUNDO). Lo pone el script del editor.")]
        [SerializeField] Vector3 haciaAfuera = Vector3.left;

        [Tooltip("Cuánto se hunde al presionarla (metros).")]
        [SerializeField] float hundir = 0.006f;

        [Tooltip("Cuánto rato queda hundida (segundos).")]
        [SerializeField] float tiempoHundida = 0.15f;

        [Tooltip("Tiempo mínimo entre dos presiones (que no se prenda y apague solo al rozarla).")]
        [SerializeField] float espera = 0.4f;

        XRSimpleInteractable interactable;
        Vector3 posInicial;                       // posición en reposo (en el mundo)
        float ultimoToque = -10f;

        void Awake()
        {
            interactable = GetComponent<XRSimpleInteractable>();
            if (player == null) player = FindFirstObjectByType<VHSPlayer>();
            if (botonOriginal == null) botonOriginal = BuscarBotonDelReproductor();
        }

        // El PushButton cuyo "On Press" llama al VHSPlayer (por si hay otros botones en la escena).
        static XRPushButton BuscarBotonDelReproductor()
        {
            foreach (var b in FindObjectsByType<XRPushButton>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                for (int i = 0; i < b.onPress.GetPersistentEventCount(); i++)
                    if (b.onPress.GetPersistentTarget(i) is VHSPlayer) return b;
            return null;
        }

        void Start() => posInicial = transform.position;   // en Start: el reproductor ya está en su lugar

        void OnEnable()
        {
            interactable.selectEntered.AddListener(AlAgarrar);
            interactable.hoverEntered.AddListener(AlTocar);
        }

        void OnDisable()
        {
            interactable.selectEntered.RemoveListener(AlAgarrar);
            interactable.hoverEntered.RemoveListener(AlTocar);
        }

        // Con el gatillo/grip apuntando o agarrando la perilla.
        void AlAgarrar(SelectEnterEventArgs args) => Presionar("grip/gatillo");

        // Igual que el PushButton: basta con TOCARLA con el dedo (poke), sin apretar nada.
        void AlTocar(HoverEnterEventArgs args)
        {
            if (args.interactorObject is XRPokeInteractor) Presionar("dedo (poke)");
        }

        void Presionar(string como)
        {
            if (Time.time - ultimoToque < espera) return;
            ultimoToque = Time.time;

            if (botonOriginal != null)
                botonOriginal.onPress.Invoke();   // TODO lo que hace el botón (reproductor + tele)
            else if (player != null)
            {
                Debug.LogWarning("[Perilla] No encontré el PushButton: solo prendo el reproductor (la tele puede no cambiar).", this);
                player.PressPower();
            }
            else { Debug.LogWarning("[Perilla] No encontré ni el PushButton ni el VHSPlayer.", this); return; }
            if (player != null)
                Debug.Log($"[Perilla] Presionada con {como} -> reproductor {(player.IsOn ? "PRENDIDO" : "APAGADO")}" +
                          (botonOriginal != null ? " (igual que el PushButton)" : ""), this);
        }

        void Update()
        {
            // Hundida un ratito después de presionarla, y vuelve suave a su lugar.
            bool hundida = Time.time - ultimoToque < tiempoHundida;
            Vector3 meta = posInicial - haciaAfuera.normalized * (hundida ? hundir : 0f);
            transform.position = Vector3.MoveTowards(transform.position, meta, 0.1f * Time.deltaTime);
        }
    }
}
