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
    /// TAPE → 11 Arreglar textura del sillón
    ///
    /// ¿Por qué se veía buggeado?
    ///  1) Los 4 cojines/apoyabrazos traen el desplegado (UV) de cubo que Blender pone por defecto: caen encima
    ///     de las partes NEGRAS de la textura y de los bordes de otras piezas → manchas negras y cuadros cortados.
    ///  2) El cuerpo está escalado distinto en cada eje en Blender (1.6 × 1.2 × 3.1) y nunca se aplicó la escala:
    ///     los cuadros de la tela salen estirados al doble a lo largo del sillón.
    ///
    /// Arreglo (sin tocar el FBX ni tu sillón en la escena):
    ///  - Usa una textura de tela REPETIBLE (Material_Color_Sofa_Tile / Material_Normal_Sofa_Tile, sacada de la misma tela).
    ///  - A cada pieza le hace un UV "de caja": cada cara toma la tela desde el lado que mira, con el MISMO tamaño
    ///    de cuadro en todo el sillón (cuadros derechos, sin estirar, sin negro).
    ///  - Guarda las mallas nuevas en Prefabs/Nuestros/Objetos/Mallas_Sillon y crea el material Sofa_Tela.
    ///  - No mueve nada. Se puede correr varias veces. Ctrl+Z lo deshace.
    /// </summary>
    public static class TapeSillon
    {
        const string Fbx = "sillon.fbx";
        const string Texturas = "Assets/_proyect/Materials/Nosotros/Texturas";
        const string ColorTile = Texturas + "/Material_Color_Sofa_Tile.png";
        const string NormalTile = Texturas + "/Material_Normal_Sofa_Tile.png";
        const string MatNuevo = "Assets/_proyect/Materials/Nosotros/Objetos/Sofa_Tela.mat";
        const string Carpeta = "Assets/_proyect/Prefabs/Nuestros/Objetos";
        const string Sub = "Mallas_Sillon";

        // Tamaño de un cuadro de la textura repetible en el mundo (metros). La textura trae 3 cuadros del tartán,
        // así que cada cuadro mide ~TamanoTile/3. Súbelo si quieres los cuadros más grandes; bájalo para más chicos.
        const float TamanoTile = 0.6f;

        [MenuItem("TAPE/11 Arreglar textura del sillón", priority = 46)]
        static void Arreglar()
        {
            // ---- 1) Las piezas del sillón en la escena (todo lo que use mallas de sillon.fbx o ya arregladas) ----
            string dir = $"{Carpeta}/{Sub}";
            var filtros = SceneManager.GetActiveScene().GetRootGameObjects()
                .SelectMany(g => g.GetComponentsInChildren<MeshFilter>(true))
                .Where(mf => mf.sharedMesh != null)
                .Where(mf =>
                {
                    string p = AssetDatabase.GetAssetPath(mf.sharedMesh);
                    return p.EndsWith("/" + Fbx) || p.StartsWith(dir);
                })
                .ToList();
            if (filtros.Count == 0)
            {
                EditorUtility.DisplayDialog("TAPE → 11", $"No encontré ningún sillón ({Fbx}) en la escena.", "Ok");
                return;
            }

            // ---- 2) Textura repetible + material ----
            if (!PrepararTextura(ColorTile, false) || !PrepararTextura(NormalTile, true))
            {
                EditorUtility.DisplayDialog("TAPE → 11",
                    "Faltan las texturas repetibles:\n\n" + ColorTile + "\n" + NormalTile +
                    "\n\nCópialas desde la descarga a esa carpeta y vuelve a correr el menú.", "Ok");
                return;
            }
            var mat = CrearMaterial(filtros);

            if (!AssetDatabase.IsValidFolder(dir)) AssetDatabase.CreateFolder(Carpeta, Sub);

            // ---- 3) UV de caja para cada pieza ----
            int n = 0;
            foreach (var mf in filtros)
            {
                // El "sillón" es el padre más alto que sigue siendo parte del modelo (para alinear la tela con él).
                Transform raiz = RaizSillon(mf.transform);
                // Si ya estaba arreglada, partimos de la malla original guardada en el FBX (para no acumular).
                Mesh fuente = MallaOriginal(mf) ?? mf.sharedMesh;

                var nueva = UvCaja(fuente, mf.transform, raiz);
                string path = $"{dir}/{Limpio(raiz.name)}_{Limpio(mf.name)}.asset";
                var vieja = AssetDatabase.LoadAssetAtPath<Mesh>(path);
                if (vieja != null) { EditorUtility.CopySerialized(nueva, vieja); nueva = vieja; }
                else AssetDatabase.CreateAsset(nueva, path);

                Undo.RecordObject(mf, "Arreglar sillón");
                mf.sharedMesh = nueva;
                var mr = mf.GetComponent<MeshRenderer>();
                if (mr != null)
                {
                    Undo.RecordObject(mr, "Arreglar sillón");
                    mr.sharedMaterials = Enumerable.Repeat(mat, Mathf.Max(1, nueva.subMeshCount)).ToArray();
                }
                n++;
            }
            AssetDatabase.SaveAssets();
            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
            Debug.Log($"<b>[TAPE]</b> 11) Sillón arreglado: {n} piezas con tela repetible y cuadros parejos. Guarda con Ctrl+S.");
        }

        // ------------------------------------------------------------------------------------------------

        /// Hace el UV "de caja". Cada triángulo mira hacia un eje (X, Y o Z del sillón) y toma la tela
        /// proyectada desde ese lado. Los vértices se separan por triángulo para que cada cara tenga su propio UV.
        static Mesh UvCaja(Mesh src, Transform pieza, Transform raiz)
        {
            var v = src.vertices; var nor = src.normals;
            bool hayNor = nor != null && nor.Length == v.Length;

            // De la pieza al espacio del sillón, en METROS reales (incluye la escala rara de Blender y la del sillón).
            Matrix4x4 aSillon = Matrix4x4.Scale(raiz.lossyScale) * raiz.worldToLocalMatrix * pieza.localToWorldMatrix;
            // Las normales se giran con la inversa transpuesta (por la escala distinta en cada eje).
            Matrix4x4 aSillonNor = aSillon.inverse.transpose;
            float porMetro = 1f / TamanoTile;

            var V = new List<Vector3>(); var N = new List<Vector3>(); var UV = new List<Vector2>();
            var m = new Mesh { name = src.name + "_Tela" };
            var tris = new List<int[]>();

            for (int s = 0; s < src.subMeshCount; s++)
            {
                var t = src.GetTriangles(s);
                var T = new int[t.Length];
                for (int i = 0; i < t.Length; i += 3)
                {
                    Vector3 a = aSillon.MultiplyPoint3x4(v[t[i]]);
                    Vector3 b = aSillon.MultiplyPoint3x4(v[t[i + 1]]);
                    Vector3 c = aSillon.MultiplyPoint3x4(v[t[i + 2]]);
                    Vector3 cara = Vector3.Cross(b - a, c - a);
                    Vector3 ax = new Vector3(Mathf.Abs(cara.x), Mathf.Abs(cara.y), Mathf.Abs(cara.z));

                    for (int k = 0; k < 3; k++)
                    {
                        int vi = t[i + k];
                        Vector3 p = k == 0 ? a : k == 1 ? b : c;
                        Vector2 uv;
                        if (ax.x >= ax.y && ax.x >= ax.z) uv = new Vector2(p.z, p.y);       // lados (mira ±X)
                        else if (ax.y >= ax.z) uv = new Vector2(p.x, p.z);                  // arriba/abajo (±Y)
                        else uv = new Vector2(p.x, p.y);                                    // frente/atrás (±Z)

                        T[i + k] = V.Count;
                        V.Add(v[vi]);
                        N.Add(hayNor ? nor[vi] : Vector3.up);
                        UV.Add(uv * porMetro);
                    }
                }
                tris.Add(T);
            }

            if (V.Count > 65000) m.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            m.SetVertices(V); m.SetNormals(N); m.SetUVs(0, UV);
            m.subMeshCount = tris.Count;
            for (int s = 0; s < tris.Count; s++) m.SetTriangles(tris[s], s);
            if (!hayNor) m.RecalculateNormals();
            m.RecalculateTangents();   // para que la textura normal (relieve de la tela) se vea bien
            m.RecalculateBounds();
            return m;
        }

        /// La malla original del FBX con el mismo nombre (si esta pieza ya fue arreglada antes).
        static Mesh MallaOriginal(MeshFilter mf)
        {
            string p = AssetDatabase.GetAssetPath(mf.sharedMesh);
            if (p.EndsWith("/" + Fbx)) return null;
            string fbx = AssetDatabase.FindAssets("sillon t:Model")
                .Select(AssetDatabase.GUIDToAssetPath).FirstOrDefault(x => x.EndsWith("/" + Fbx));
            if (fbx == null) return null;
            string nombre = mf.sharedMesh.name.Replace("_Tela", "");
            return AssetDatabase.LoadAllAssetsAtPath(fbx).OfType<Mesh>().FirstOrDefault(x => x.name == nombre);
        }

        /// Sube por los padres mientras sigan siendo parte del mismo sillón (el objeto "sillon" de la escena).
        static Transform RaizSillon(Transform t)
        {
            var raiz = PrefabUtility.GetNearestPrefabInstanceRoot(t.gameObject);
            if (raiz != null) return raiz.transform;
            while (t.parent != null && t.parent.GetComponentsInChildren<MeshFilter>(true).All(f =>
                       f.sharedMesh == null || AssetDatabase.GetAssetPath(f.sharedMesh).EndsWith("/" + Fbx) ||
                       AssetDatabase.GetAssetPath(f.sharedMesh).Contains(Sub)))
                t = t.parent;
            return t;
        }

        /// Deja la textura en "Repeat" (para que se repita sin cortes) y la normal como Normal Map.
        static bool PrepararTextura(string path, bool normal)
        {
            var imp = AssetImporter.GetAtPath(path) as TextureImporter;
            if (imp == null) return false;
            bool cambio = false;
            if (imp.wrapMode != TextureWrapMode.Repeat) { imp.wrapMode = TextureWrapMode.Repeat; cambio = true; }
            if (normal && imp.textureType != TextureImporterType.NormalMap) { imp.textureType = TextureImporterType.NormalMap; cambio = true; }
            if (!normal && !imp.sRGBTexture) { imp.sRGBTexture = true; cambio = true; }
            if (imp.anisoLevel < 4) { imp.anisoLevel = 4; cambio = true; }   // la tela se ve nítida aunque la mires de lado
            if (cambio) imp.SaveAndReimport();
            return true;
        }

        /// Material nuevo "Sofa_Tela": copia del material Sofa que ya tenías (mismo brillo/color), con la tela repetible.
        static Material CrearMaterial(List<MeshFilter> filtros)
        {
            var mat = AssetDatabase.LoadAssetAtPath<Material>(MatNuevo);
            if (mat == null)
            {
                var original = filtros.Select(f => f.GetComponent<MeshRenderer>())
                    .Where(r => r != null).SelectMany(r => r.sharedMaterials)
                    .FirstOrDefault(x => x != null && x.name != "Sofa_Tela");
                mat = original != null ? new Material(original)
                                       : new Material(Shader.Find("Universal Render Pipeline/Lit"));
                AssetDatabase.CreateAsset(mat, MatNuevo);
            }
            var col = AssetDatabase.LoadAssetAtPath<Texture2D>(ColorTile);
            var nor = AssetDatabase.LoadAssetAtPath<Texture2D>(NormalTile);
            mat.SetTexture("_BaseMap", col); mat.SetTexture("_MainTex", col);
            mat.SetTextureScale("_BaseMap", Vector2.one); mat.SetTextureOffset("_BaseMap", Vector2.zero);
            mat.SetTexture("_BumpMap", nor);
            mat.SetFloat("_BumpScale", 0.7f);   // relieve suave (en algunas caras la tela queda espejada)
            mat.EnableKeyword("_NORMALMAP");
            EditorUtility.SetDirty(mat);
            return mat;
        }

        static string Limpio(string s) => new string(s.Select(ch => char.IsLetterOrDigit(ch) ? ch : '_').ToArray());
    }
}
#endif
