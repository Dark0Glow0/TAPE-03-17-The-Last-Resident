#if UNITY_EDITOR
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Tape0317.EditorTools
{
    /// <summary>
    /// TAPE → 10 Caras por los dos lados (marcos, puertas, ventanas, paredes)
    /// En Unity cada cara se ve por UN solo lado (el de su normal). Algunas piezas de la casa tienen caras
    /// que miran solo hacia adentro: desde adentro se ven, pero desde afuera desaparecen (se ve "hueco").
    /// Este menú duplica cada cara hacia el otro lado (misma forma, mirando al revés), así se ven por los dos lados.
    ///  - No toca el FBX: guarda una copia de cada malla en Prefabs/Nuestros/Casa/Mallas_DosCaras y se la pone.
    ///  - El collider sigue usando la malla original (no hace falta doblarla).
    ///  - Cuesta casi nada: son piezas de pocos polígonos.
    /// Se puede correr varias veces (no las vuelve a duplicar). Ctrl+Z lo deshace.
    /// </summary>
    public static class TapeMarcos
    {
        const string CasaNombre = "Cabana_Optimizada";
        const string Carpeta = "Assets/_proyect/Prefabs/Nuestros/Casa";
        const string Sub = "Mallas_DosCaras";

        // Piezas que se doblan (por el comienzo del nombre). El vidrio NO (es transparente y se vería doble).
        static readonly string[] Prefijos = { "Marco", "Puerta", "Madera puerta", "Ventana", "Pared" };

        [MenuItem("TAPE/10 Caras por los dos lados (marcos, puertas, ventanas)", priority = 45)]
        static void DosCaras()
        {
            var casa = SceneManager.GetActiveScene().GetRootGameObjects()
                .SelectMany(g => g.GetComponentsInChildren<Transform>(true))
                .FirstOrDefault(t => t.name == CasaNombre);
            if (casa == null) { Debug.LogWarning($"[TAPE] No encontré '{CasaNombre}'."); return; }

            string dir = $"{Carpeta}/{Sub}";
            if (!AssetDatabase.IsValidFolder(dir)) AssetDatabase.CreateFolder(Carpeta, Sub);

            int n = 0, ya = 0;
            foreach (var mf in casa.GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf.sharedMesh == null || !Prefijos.Any(p => mf.name.StartsWith(p))) continue;

                // ¿Ya está doblada? (su malla es una de las que guardamos)
                if (AssetDatabase.GetAssetPath(mf.sharedMesh).StartsWith(dir)) { ya++; continue; }

                var doble = Doblar(mf.sharedMesh);
                string path = $"{dir}/{Limpio(mf.name)}.asset";
                if (AssetDatabase.LoadAssetAtPath<Mesh>(path) != null) AssetDatabase.DeleteAsset(path);
                AssetDatabase.CreateAsset(doble, path);

                Undo.RecordObject(mf, "Dos caras");
                mf.sharedMesh = doble;
                n++;
            }
            AssetDatabase.SaveAssets();
            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
            Debug.Log($"<b>[TAPE]</b> 10) {n} piezas ahora se ven por los dos lados ({ya} ya estaban). Guarda con Ctrl+S.", casa);
        }

        // Copia de la malla + cada triángulo otra vez al revés (normales invertidas).
        static Mesh Doblar(Mesh src)
        {
            var v = src.vertices; var nor = src.normals; var tan = src.tangents;
            var uv = src.uv; var uv2 = src.uv2;
            int c = v.Length;

            var V = new Vector3[c * 2]; var N = new Vector3[c * 2];
            v.CopyTo(V, 0); v.CopyTo(V, c);
            bool hayNor = nor != null && nor.Length == c;
            for (int i = 0; i < c; i++)
            {
                N[i] = hayNor ? nor[i] : Vector3.up;
                N[i + c] = -N[i];   // el lado de atrás mira al revés (así se ilumina bien)
            }

            var m = new Mesh { name = src.name + "_DosCaras" };
            if (c * 2 > 65000) m.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            m.vertices = V; m.normals = N;
            if (uv != null && uv.Length == c) m.uv = uv.Concat(uv).ToArray();
            if (uv2 != null && uv2.Length == c) m.uv2 = uv2.Concat(uv2).ToArray();

            m.subMeshCount = src.subMeshCount;
            for (int s = 0; s < src.subMeshCount; s++)
            {
                var t = src.GetTriangles(s);
                var T = new int[t.Length * 2];
                t.CopyTo(T, 0);
                for (int i = 0; i < t.Length; i += 3)
                {
                    // Mismo triángulo con el orden al revés -> mira para el otro lado.
                    T[t.Length + i]     = t[i] + c;
                    T[t.Length + i + 1] = t[i + 2] + c;
                    T[t.Length + i + 2] = t[i + 1] + c;
                }
                m.SetTriangles(T, s);
            }
            if (!hayNor) m.RecalculateNormals();
            if (tan != null && tan.Length == c) m.RecalculateTangents();
            m.RecalculateBounds();
            return m;
        }

        static string Limpio(string s) => new string(s.Select(ch => char.IsLetterOrDigit(ch) ? ch : '_').ToArray());
    }
}
#endif
