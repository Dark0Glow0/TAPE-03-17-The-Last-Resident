#if UNITY_EDITOR
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Tape0317.EditorTools
{
    /// <summary>
    /// Protege lo que ordenaste a mano: los menús que BORRAN y vuelven a poner cosas
    /// (2 Casa, 3 Muebles, 6 Luces, 7 Cajas, TODO) primero preguntan si ya existe lo que van a rehacer.
    /// "Cancelar" es el botón por defecto (si aprietas Enter sin leer, no pasa nada).
    /// El menú "8 Decorar" no pregunta porque ya NO mueve nada de lo que existe (solo agrega lo que falta).
    /// </summary>
    public static class TapeProteger
    {
        // Mientras corre "TODO" se pregunta una sola vez (no 4 veces seguidas).
        public static bool YaConfirmado;

        /// <param name="menu">Nombre del menú (para el mensaje).</param>
        /// <param name="grupo">Objeto de la escena que el menú rehace (ej. "Muebles_Casa"). Si no existe, no pregunta.</param>
        public static bool Ok(string menu, string grupo)
        {
            if (YaConfirmado) return true;
            if (grupo != null && !Existe(grupo)) return true;   // primera vez: no hay nada que perder
            return EditorUtility.DisplayDialog($"TAPE → {menu}",
                $"'{grupo ?? "la casa"}' ya está armado en la escena.\n\n" +
                "Este menú lo vuelve a poner donde dice el script: LO QUE MOVISTE A MANO SE PIERDE.\n" +
                "(Si te equivocas, Ctrl+Z lo deshace.)\n\n¿Seguro?",
                "Sí, rehacer", "Cancelar");
        }

        static bool Existe(string nombre) =>
            SceneManager.GetActiveScene().GetRootGameObjects()
                .SelectMany(g => g.GetComponentsInChildren<Transform>(true))
                .Any(t => t.name == nombre);
    }
}
#endif
