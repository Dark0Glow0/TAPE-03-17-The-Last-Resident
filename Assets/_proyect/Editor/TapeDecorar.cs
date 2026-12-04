#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Tape0317.EditorTools
{
    /// <summary>
    /// TAPE → 8 Decorar (cocina, living y piezas)
    ///  1) Materiales: a cada modelo de Poly Haven (Prefabs/Ambiente/Cocina y /Muebles) le crea sus materiales URP
    ///     con su color (_diff) y su normal (_nor_gl), y los deja puestos en el FBX (todas las copias los usan).
    ///  2) Pone los objetos en la casa:
    ///     - COCINA: cocina eléctrica contra la pared del fondo (con hervidor y sartén encima), vitrina en la pared
    ///       derecha (con comida encima), microondas sobre el refri, 2 pisos de bar en la mesa, y la MESA llena:
    ///       juego de té, copas y ollas + teteras de DISTINTOS tamaños.
    ///     - LIVING: estante azul donde estaba la "Libreria2" (que venía vacía) y una mesita al lado con la RADIO
    ///       y las botellas de vino.
    ///     - PIEZAS (modelos nuestros): cama + velador con lámpara en la pieza 1; repisa con libros en la pieza 2.
    ///  3) Ollas y teteras: cada una queda dentro de un objeto "pivote" en su base (antes el pivote del FBX estaba lejísimo).
    /// Los modelos de Poly Haven vienen en tamaño real (metros): no se escalan.
    /// Se puede correr las veces que quieras: NO mueve lo que ya está en "Decoracion_Casa" (respeta lo que ordenaste
    /// a mano), solo agrega lo que falta. "8b Decorar DESDE CERO" borra todo y lo vuelve a armar.
    /// </summary>
    public static class TapeDecorar
    {
        const string Ambiente = "Assets/_proyect/Prefabs/Ambiente";
        static readonly string[] Carpetas = { Ambiente + "/Cocina", Ambiente + "/Muebles" };
        const string ObjFbxDir = "Assets/_proyect/Prefabs/Nuestros/Objetos";
        const string CasaNombre = "Cabana_Optimizada";

        // Hacia dónde mira el FRENTE de los modelos de Poly Haven al importarlos (grados).
        // Si los muebles quedan mirando a la pared, cambia 0 por 180 y vuelve a correr el menú.
        const float FrentePolyHaven = 0f;

        // ------------------------------------------------------------------ QUÉ VA DÓNDE
        // tipo: "piso" = en el suelo (con pared opcional) · "sobre" = encima de otro objeto (dx, dz = corrimiento desde su centro)
        class Pieza
        {
            public string nombre, modelo, sobre; public float x, z, mira; public float dx, dz; public float tam;
            public Vector3 pared; public float paredCoord; public bool collider; public bool pivote;
            public float nivel;   // > 0: va en una repisa, a esta altura (fracción del alto del mueble de abajo)
        }

        static Pieza Piso(string nombre, string modelo, float x, float z, float mira, Vector3 pared = default, float paredCoord = 0f, float tam = 0f) =>
            new Pieza { nombre = nombre, modelo = modelo, x = x, z = z, mira = mira, pared = pared, paredCoord = paredCoord, tam = tam, collider = true };

        static Pieza Sobre(string nombre, string modelo, string sobre, float dx, float dz, float mira, float tam = 0f, bool pivote = false) =>
            new Pieza { nombre = nombre, modelo = modelo, sobre = sobre, dx = dx, dz = dz, mira = mira, tam = tam, pivote = pivote };

        // En una repisa del mueble "sobre": "nivel" = altura de esa repisa / alto total del mueble.
        static Pieza EnRepisa(string nombre, string modelo, string sobre, float nivel, float dx, float dz, float mira, float tam) =>
            new Pieza { nombre = nombre, modelo = modelo, sobre = sobre, nivel = nivel, dx = dx, dz = dz, mira = mira, tam = tam };

        // Repisas de Shelves.fbx (medidas del modelo: 2 m de alto, tablas arriba a 0.44 / 0.82 / 1.19 / 1.57 m).
        const float Repisa1 = 0.222f, Repisa2 = 0.409f, Repisa3 = 0.596f, Repisa4 = 0.783f;

        // "mira" = hacia dónde queda el frente (grados del mundo: 0 = +Z, 90 = +X, 180 = -Z, -90 = -X).
        // tam = 0 -> tamaño real del modelo; tam > 0 -> lado más largo en metros (para los modelos nuestros).
        static readonly Pieza[] Lista =
        {
            // ---------------- COCINA (pieza de atrás a la derecha: X 1.6..5.6, Z 11.8..17.8) ----------------
            Piso("Cocina_Electrica", "Cocina/electric_stove_1k",            3.2f, 17.3f, 180f, Vector3.forward, 17.73f),
            Sobre("Hervidor",        "Cocina/vintage_electric_kettle_1k",  "Cocina_Electrica", -0.15f, 0.05f, 200f),
            Sobre("Sarten",          "Cocina/brass_pan_01_1k",             "Cocina_Electrica",  0.15f, 0.0f, 150f),
            Piso("Vitrina",          "Muebles/vintage_cabinet_01_1k",      5.3f, 13.1f, -90f, Vector3.right, 5.6f),
            Sobre("Comida",          "Cocina/long_life_food_1k",           "Vitrina", 0f, 0f, -90f),
            Sobre("Microondas",      "Cocina/vintage_microwave_1k",        "Refrigerador", 0f, 0f, 180f),
            Piso("Piso_Bar_1",       "Muebles/bar_chair_round_01_1k",      3.6f, 14.05f, 0f),
            Piso("Piso_Bar_2",       "Muebles/bar_chair_round_01_1k",      3.6f, 15.55f, 180f),
            // Mesa de la cocina: juego de té, copas, y ollas/teteras de distintos tamaños.
            Sobre("Juego_Te",        "Cocina/tea_set_01_1k",               "Mesa",  0.05f,  0.0f, 0f),
            Sobre("Copas",           "Cocina/brass_goblets_1k",            "Mesa", -0.45f,  0.2f, 30f),
            Sobre("Olla_Grande",     "Olla",                               "Mesa",  0.42f,  0.18f, 0f,   0.34f, pivote: true),
            Sobre("Olla_Chica",      "Olla",                               "Mesa",  0.45f, -0.2f,  40f,  0.22f, pivote: true),
            Sobre("Tetera_Grande",   "Tetera",                             "Mesa", -0.35f, -0.22f, 210f, 0.26f, pivote: true),
            Sobre("Tetera_Chica",    "Tetera",                             "Mesa", -0.12f, -0.28f, 160f, 0.17f, pivote: true),

            // ---------------- LIVING (pared izquierda, donde estaba Libreria2) ----------------
            Piso("Estante_Azul",     "Muebles/painted_wooden_cabinet_02_1k", -5.0f, 8.4f, 90f, Vector3.left, -5.11f),
            Piso("Mesita_Radio",     "Muebles/small_wooden_table_01_1k",    -4.8f, 6.7f, 90f, Vector3.left, -5.11f),
            Sobre("Botellas",        "Cocina/wine_bottles_01_1k",           "Mesita_Radio", 0f, -0.15f, 70f),

            // ---------------- MODELOS NUESTROS (Bed, Lamp, Shelves, Books) ----------------
            // PIEZA 1 (abajo a la izquierda: X -5.1..-2.75, Z 9.15..13.25, puerta en la pared de la derecha):
            // cama con la cabecera contra la pared del fondo (z 13.25) y un velador al lado con la lámpara.
            Piso("Cama",             "Bed",                                 -4.43f, 12.2f, 180f, Vector3.forward, 13.25f, tam: 2.0f),
            Piso("Velador",          "Muebles/small_wooden_table_01_1k",    -3.35f, 12.95f, 180f, Vector3.forward, 13.25f),
            Sobre("Lampara",         "Lamp",                                "Velador", 0f, 0f, 20f, 0.42f),
            // PIEZA 2 (arriba a la izquierda: X -5.1..-2.75, Z 13.35..17.75): repisa contra la pared izquierda, con libros.
            Piso("Repisa",           "Shelves",                             -4.9f, 15.0f, 90f, Vector3.left, -5.11f, tam: 2.0f),
            EnRepisa("Libros_1",     "Books",                               "Repisa", Repisa1, 0f, -0.25f, 90f, 0.30f),
            EnRepisa("Libros_2",     "Books",                               "Repisa", Repisa2, 0f,  0.20f, 90f, 0.30f),
            EnRepisa("Libros_3",     "Books",                               "Repisa", Repisa3, 0f, -0.10f, 270f, 0.30f),
            EnRepisa("Libros_4",     "Books",                               "Repisa", Repisa4, 0f,  0.28f, 90f, 0.30f),
        };

        // La radio (de "3 Muebles") se pasa a la mesita nueva.
        const string RadioNombre = "Radio";
        const string RadioSobre = "Mesita_Radio";

        // ------------------------------------------------------------------ MENÚ
        [MenuItem("TAPE/8  Decorar (cocina, living y piezas)", priority = 42)]
        public static void Decorar() => Decorar(false);

        // Borra TODA la decoración y la vuelve a poner en las posiciones del script (pierdes lo que ordenaste a mano).
        [MenuItem("TAPE/8b Decorar DESDE CERO (borra lo ordenado a mano)", priority = 43)]
        static void DecorarDesdeCero()
        {
            if (!EditorUtility.DisplayDialog("Decorar desde cero",
                    "Esto BORRA 'Decoracion_Casa' y vuelve a poner todo donde dice el script.\n" +
                    "Lo que ordenaste a mano se pierde (puedes deshacer con Ctrl+Z).", "Sí, borrar", "Cancelar")) return;
            Decorar(true);
        }

        /// <summary>
        /// desdeCero = false (normal): NO mueve nada de lo que ya existe en 'Decoracion_Casa'.
        /// Solo agrega los objetos que faltan (ej. la cama o los libros nuevos) y actualiza los materiales.
        /// Si quieres que un objeto se vuelva a poner donde dice el script, bórralo a mano y corre el menú.
        /// </summary>
        public static void Decorar(bool desdeCero)
        {
            MaterialesPolyHaven();
            MaterialesNuestros();

            // v4.1: "Decoracion_Casa" va en la raíz (existe en el presente Y en el pasado). Si ya existe, se deja donde esté.
            var root = Buscar("Decoracion_Casa");
            Transform padre = root != null ? root.transform.parent : null;
            if (root != null && desdeCero)
            {
                // Lo que metiste tú a la decoración y no es del script (ej. Reloj, Mesa_vhs) NO se borra:
                // se saca afuera antes y se vuelve a meter después.
                var nombres = new HashSet<string>(Lista.Select(x => x.nombre));
                var tuyos = root.transform.Cast<Transform>().Where(t => !nombres.Contains(t.name)).ToList();
                foreach (var t in tuyos) Undo.SetTransformParent(t, null, "Decorar");
                Undo.DestroyObjectImmediate(root); root = null;
                root = new GameObject("Decoracion_Casa");
                Undo.RegisterCreatedObjectUndo(root, "Decorar");
                if (padre != null) Undo.SetTransformParent(root.transform, padre, "Decorar");
                foreach (var t in tuyos) Undo.SetTransformParent(t, root.transform, "Decorar");
            }
            if (root == null)
            {
                root = new GameObject("Decoracion_Casa");
                Undo.RegisterCreatedObjectUndo(root, "Decorar");
            }

            // La "Libreria2" venía vacía (sin mallas): la apagamos para que no estorbe.
            var lib = BuscarMueble("Libreria2");
            if (lib != null && lib.activeSelf && Limites(lib).size == Vector3.zero) { Undo.RecordObject(lib, "Decorar"); lib.SetActive(false); }

            var puestos = new Dictionary<string, GameObject>();
            int nuevos = 0, respetados = 0;
            foreach (var p in Lista)
            {
                // ¿Ya existe (lo pusiste o lo moviste tú)? -> se deja EXACTAMENTE donde está.
                var ya = root.transform.Find(p.nombre);
                if (ya != null) { puestos[p.nombre] = ya.gameObject; respetados++; continue; }

                var go = Poner(p, root.transform, puestos);
                if (go == null) continue;
                puestos[p.nombre] = go;
                nuevos++;
                if (p.nombre == RadioSobre) PonerRadio(go);   // la radio solo se mueve si la mesita es nueva
            }

            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
            Debug.Log($"<b>[TAPE]</b> 8) {nuevos} objetos nuevos; {respetados} que ya estaban se dejaron donde los tenías. " +
                      "Para volver a poner uno donde dice el script, bórralo y corre el menú. Guarda con Ctrl+S.", root);
        }

        // La radio (de "3 Muebles") arriba de la mesita.
        static void PonerRadio(GameObject mesita)
        {
            var radio = BuscarMueble(RadioNombre);
            if (radio == null) return;
            Undo.RecordObject(radio.transform, "Radio");
            var bm = Limites(mesita); var br = Limites(radio);
            radio.transform.position += new Vector3(bm.center.x - br.center.x, bm.max.y - br.min.y + 0.002f, bm.center.z + 0.12f - br.center.z);
        }

        // ------------------------------------------------------------------ PONER UNA PIEZA
        static GameObject Poner(Pieza p, Transform root, Dictionary<string, GameObject> puestos)
        {
            bool nuestro = !p.modelo.Contains("/");
            string path = nuestro ? RutaNuestro(p.modelo) : $"{Ambiente}/{p.modelo}.fbx";
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (prefab == null) { Debug.LogWarning($"[TAPE] No encontré {path}"); return null; }

            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            Undo.RegisterCreatedObjectUndo(go, "Decorar");
            go.name = p.nombre;
            float yaw = p.mira + (nuestro ? 0f : FrentePolyHaven);
            go.transform.rotation = Quaternion.Euler(0f, yaw, 0f) * prefab.transform.rotation;

            if (p.tam > 0f)
            {
                var b0 = Limites(go);
                float largo = Mathf.Max(b0.size.x, Mathf.Max(b0.size.y, b0.size.z));
                if (largo > 0.0001f) go.transform.localScale *= p.tam / largo;
            }

            // Pivote en la base: un objeto vacío abajo al centro, con el modelo adentro.
            GameObject raiz = go;
            if (p.pivote)
            {
                var b = Limites(go);
                raiz = new GameObject(p.nombre);
                Undo.RegisterCreatedObjectUndo(raiz, "Decorar");
                raiz.transform.position = new Vector3(b.center.x, b.min.y, b.center.z);
                go.name = p.nombre + "_Modelo";
                go.transform.SetParent(raiz.transform, true);
            }
            raiz.transform.SetParent(root, true);

            // Dónde va.
            Vector3 destino; float baseY;
            if (p.sobre != null)
            {
                GameObject abajo = puestos.TryGetValue(p.sobre, out var a) ? a : BuscarMueble(p.sobre);
                if (abajo == null) { Debug.LogWarning($"[TAPE] {p.nombre}: no encontré '{p.sobre}'."); Object.DestroyImmediate(raiz); return null; }
                var bb = Limites(abajo);
                // Corrimiento dentro de la superficie (sin salirse del borde).
                float x = Mathf.Clamp(bb.center.x + p.dx, bb.min.x + 0.08f, bb.max.x - 0.08f);
                float z = Mathf.Clamp(bb.center.z + p.dz, bb.min.z + 0.08f, bb.max.z - 0.08f);
                destino = new Vector3(x, 0f, z);
                // Altura de la superficie JUSTO en ese punto (rayo contra el mueble de abajo):
                // así el hervidor queda sobre la cocina y no a la altura del panel de atrás.
                baseY = p.nivel > 0f
                    ? bb.min.y + p.nivel * bb.size.y + 0.002f     // en una repisa (no arriba del mueble)
                    : Superficie(abajo, x, z, bb.max.y);
            }
            else
            {
                destino = new Vector3(p.x, 0f, p.z);
                baseY = PisoReal(new Vector3(p.x, 0f, p.z));
            }

            var bl = Limites(raiz);
            raiz.transform.position += new Vector3(destino.x - bl.center.x, baseY - bl.min.y, destino.z - bl.center.z);

            // Pegar a la pared.
            if (p.pared != Vector3.zero)
            {
                bl = Limites(raiz);
                Vector3 d = Vector3.zero;
                if (p.pared.x < 0) d.x = (p.paredCoord + 0.02f) - bl.min.x;
                if (p.pared.x > 0) d.x = (p.paredCoord - 0.02f) - bl.max.x;
                if (p.pared.z < 0) d.z = (p.paredCoord + 0.02f) - bl.min.z;
                if (p.pared.z > 0) d.z = (p.paredCoord - 0.02f) - bl.max.z;
                raiz.transform.position += d;
            }

            // Muebles grandes con collider (no se atraviesan). Las cosas chicas de encima, sin collider.
            // Mallas muy pesadas (ej. el colchón de la cama) llevan una caja simple: un MeshCollider de 300 mil triángulos mata el Quest.
            if (p.collider)
                foreach (var mf in raiz.GetComponentsInChildren<MeshFilter>(true))
                {
                    if (mf.GetComponent<Collider>() != null) continue;
                    bool pesada = mf.sharedMesh != null && mf.sharedMesh.triangles.Length / 3 > 20000;
                    if (pesada) mf.gameObject.AddComponent<BoxCollider>();
                    else mf.gameObject.AddComponent<MeshCollider>();
                }

            foreach (var t in raiz.GetComponentsInChildren<Transform>(true))
                GameObjectUtility.SetStaticEditorFlags(t.gameObject, StaticEditorFlags.BatchingStatic);
            return raiz;
        }

        // ------------------------------------------------------------------ MATERIALES POLY HAVEN
        // Cada FBX trae sus materiales adentro con el nombre del set de texturas (ej. "tea_set_01").
        // Creamos uno URP por cada uno, con su _diff (color) y _nor_gl (normal), y lo dejamos "remapeado" en el FBX.
        static void MaterialesPolyHaven()
        {
            var lit = Shader.Find("Universal Render Pipeline/Lit");
            foreach (string carpeta in Carpetas)
            {
                if (!AssetDatabase.IsValidFolder(carpeta)) continue;
                string matDir = carpeta + "/Materiales";
                if (!AssetDatabase.IsValidFolder(matDir)) AssetDatabase.CreateFolder(carpeta, "Materiales");

                // Texturas: se buscan en TODAS las carpetas "textures" de Ambiente (Cocina y Muebles).
                // Ojo: las del estante azul (painted_wooden_cabinet_02) quedaron en Cocina/textures aunque el FBX está en Muebles;
                // antes solo se buscaba en la carpeta del mismo FBX y por eso el estante salía BLANCO.
                var tex = AssetDatabase.FindAssets("t:Texture2D", Carpetas.Select(c => c + "/textures").Where(AssetDatabase.IsValidFolder).ToArray())
                    .Select(AssetDatabase.GUIDToAssetPath)
                    .GroupBy(x => Path.GetFileNameWithoutExtension(x).ToLowerInvariant())
                    .ToDictionary(g => g.Key, g => g.First());

                foreach (string guid in AssetDatabase.FindAssets("t:Model", new[] { carpeta }))
                {
                    string path = AssetDatabase.GUIDToAssetPath(guid);
                    if (Path.GetDirectoryName(path).Replace('\\', '/') != carpeta) continue;   // solo los FBX de esta carpeta
                    var imp = AssetImporter.GetAtPath(path) as ModelImporter;
                    if (imp == null) continue;

                    string fbxKey = Path.GetFileNameWithoutExtension(path).ToLowerInvariant().Replace("_1k", "");
                    var internos = AssetDatabase.LoadAllAssetsAtPath(path).OfType<Material>().Select(m => m.name).Distinct().ToList();
                    var remaps = imp.GetExternalObjectMap();
                    foreach (var r in remaps) if (r.Key.type == typeof(Material) && !internos.Contains(r.Key.name)) internos.Add(r.Key.name);

                    bool cambio = false;
                    foreach (string matName in internos)
                    {
                        string key = System.Text.RegularExpressions.Regex.Replace(matName.ToLowerInvariant(), @"\.\d+$", "");
                        string set = ElegirSet(tex.Keys, key, fbxKey);

                        string matPath = $"{matDir}/{Limpio(matName)}.mat";
                        var mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
                        if (mat == null) { mat = new Material(lit); AssetDatabase.CreateAsset(mat, matPath); }
                        if (mat.shader != lit) mat.shader = lit;

                        var colT = Cargar(tex, set + "_diff_1k", false);
                        var norT = Cargar(tex, set + "_nor_gl_1k", true);
                        if (colT != null) { mat.SetTexture("_BaseMap", colT); mat.SetColor("_BaseColor", Color.white); }
                        if (norT != null) { mat.SetTexture("_BumpMap", norT); mat.SetFloat("_BumpScale", 1f); mat.EnableKeyword("_NORMALMAP"); }

                        // Metales (bronce, hervidor, cocina): un poco metálicos y con brillo. El resto, mate.
                        bool metal = key.Contains("brass") || key.Contains("goblet") || key.Contains("pan") ||
                                     key.Contains("kettle") || key.Contains("stove") || key.Contains("microwave");
                        mat.SetFloat("_Metallic", metal ? 0.5f : 0f);
                        mat.SetFloat("_Smoothness", metal ? 0.45f : 0.25f);
                        EditorUtility.SetDirty(mat);

                        var id = new AssetImporter.SourceAssetIdentifier(typeof(Material), matName);
                        if (!remaps.TryGetValue(id, out var actual) || actual != mat) { imp.AddRemap(id, mat); cambio = true; }

                        if (colT == null) Debug.LogWarning($"[TAPE] {Path.GetFileName(path)} / {matName}: no encontré la textura '{set}_diff_1k' (queda blanco).", mat);
                        Debug.Log($"[TAPE] {Path.GetFileName(path)} / {matName}  ←  {(colT ? colT.name : "-")} + {(norT ? norT.name : "-")}", mat);
                    }
                    if (cambio) imp.SaveAndReimport();
                }
            }
            AssetDatabase.SaveAssets();
        }

        // ------------------------------------------------------------------ MATERIALES DE LOS MODELOS NUESTROS
        // Bed / Lamp / Shelves / Books vienen de Blender con materiales de nodos (Unity no los entiende y quedan grises).
        // Les hacemos materiales URP con color. Si encuentra la textura de tela del colchón (fabrics_0080_color), se la pone.
        // Para cambiar un color: edítalo en Prefabs/Nuestros/Objetos/Materiales (no se pisa si ya le pusiste textura a mano).
        static readonly Dictionary<string, Color> ColoresNuestros = new Dictionary<string, Color>
        {
            { "Madera_oscura",        new Color(0.25f, 0.16f, 0.10f) },
            { "Colchon2",             new Color(0.78f, 0.74f, 0.66f) },
            { "Lamp_base_material",   new Color(0.30f, 0.20f, 0.12f) },
            { "Lampholder_material",  new Color(0.15f, 0.15f, 0.15f) },
            { "Lamp_Bulb",            new Color(1.00f, 0.90f, 0.70f) },
            { "Lampstrings_material", new Color(0.10f, 0.10f, 0.10f) },
            { "Lampshade_material",   new Color(0.80f, 0.65f, 0.45f) },
            { "Shelves_material",     new Color(0.36f, 0.24f, 0.15f) },
            { "Book0_material",       new Color(0.45f, 0.08f, 0.07f) },   // tapas de libros: rojo, verde, azul, café, mostaza
            { "Book1_material",       new Color(0.10f, 0.25f, 0.14f) },
            { "Book2_material",       new Color(0.10f, 0.15f, 0.32f) },
            { "Book3_material",       new Color(0.30f, 0.18f, 0.10f) },
            { "Book4_material",       new Color(0.55f, 0.42f, 0.12f) },
        };
        static readonly Color PapelViejo = new Color(0.85f, 0.80f, 0.66f);   // las hojas (BookN_side_material)

        static void MaterialesNuestros()
        {
            var lit = Shader.Find("Universal Render Pipeline/Lit");
            string matDir = ObjFbxDir + "/Materiales";
            if (AssetDatabase.IsValidFolder(ObjFbxDir) && !AssetDatabase.IsValidFolder(matDir)) AssetDatabase.CreateFolder(ObjFbxDir, "Materiales");
            if (!AssetDatabase.IsValidFolder(matDir)) return;

            var tela = AssetDatabase.FindAssets("fabrics_0080_color t:Texture2D").Select(AssetDatabase.GUIDToAssetPath).FirstOrDefault();

            foreach (string modelo in new[] { "Bed", "Lamp", "Shelves", "Books" })
            {
                string path = RutaNuestro(modelo);
                var imp = AssetImporter.GetAtPath(path) as ModelImporter;
                if (imp == null) continue;
                var internos = AssetDatabase.LoadAllAssetsAtPath(path).OfType<Material>().Select(m => m.name).Distinct().ToList();
                var remaps = imp.GetExternalObjectMap();
                foreach (var r in remaps) if (r.Key.type == typeof(Material) && !internos.Contains(r.Key.name)) internos.Add(r.Key.name);

                bool cambio = false;
                foreach (string matName in internos)
                {
                    string matPath = $"{matDir}/{Limpio(matName)}.mat";
                    var mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
                    bool nuevo = mat == null;
                    if (nuevo)
                    {
                        mat = new Material(lit);
                        Color c = matName.Contains("_side_") ? PapelViejo
                                : ColoresNuestros.TryGetValue(matName, out var col) ? col : new Color(0.5f, 0.45f, 0.4f);
                        mat.SetColor("_BaseColor", c);
                        mat.SetFloat("_Smoothness", 0.15f);
                        if (matName == "Lamp_Bulb")
                        {
                            // Ampolleta: brilla un poquito (sin luz real, para no gastar en el Quest).
                            mat.EnableKeyword("_EMISSION");
                            mat.SetColor("_EmissionColor", new Color(1f, 0.85f, 0.6f) * 1.5f);
                            mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
                        }
                        if (matName == "Colchon2" && tela != null)
                        {
                            var t = AssetDatabase.LoadAssetAtPath<Texture2D>(tela);
                            mat.SetTexture("_BaseMap", t); mat.SetColor("_BaseColor", Color.white);
                        }
                        AssetDatabase.CreateAsset(mat, matPath);
                    }
                    var id = new AssetImporter.SourceAssetIdentifier(typeof(Material), matName);
                    if (!remaps.TryGetValue(id, out var actual) || actual != mat) { imp.AddRemap(id, mat); cambio = true; }
                }
                if (cambio) imp.SaveAndReimport();
                Debug.Log($"[TAPE] Materiales de {modelo}.fbx listos ({internos.Count}).");
            }
            AssetDatabase.SaveAssets();
        }

        // Busca el FBX nuestro: primero en Prefabs/Nuestros/Objetos, si no, en cualquier carpeta de _proyect
        // (nombre exacto, con mayúscula: así no se confunde con el "bed.fbx" de Kenney).
        static string RutaNuestro(string modelo)
        {
            string directo = $"{ObjFbxDir}/{modelo}.fbx";
            if (AssetDatabase.LoadAssetAtPath<GameObject>(directo) != null) return directo;
            return AssetDatabase.FindAssets(modelo + " t:Model", new[] { "Assets/_proyect" })
                .Select(AssetDatabase.GUIDToAssetPath)
                .FirstOrDefault(x => Path.GetFileNameWithoutExtension(x) == modelo) ?? directo;
        }

        // El set de texturas que corresponde al material: igual al nombre, o el más largo que calce, o el del FBX.
        static string ElegirSet(IEnumerable<string> texturas, string key, string fbxKey)
        {
            var sets = texturas.Where(t => t.EndsWith("_diff_1k")).Select(t => t.Substring(0, t.Length - "_diff_1k".Length)).ToList();
            if (sets.Contains(key)) return key;
            var cand = sets.Where(s => key.StartsWith(s) || s.StartsWith(key)).OrderByDescending(s => s.Length).FirstOrDefault();
            if (cand != null) return cand;
            return sets.Contains(fbxKey) ? fbxKey : key;
        }

        static Texture2D Cargar(Dictionary<string, string> tex, string nombre, bool normal)
        {
            if (!tex.TryGetValue(nombre.ToLowerInvariant(), out var path)) return null;
            var imp = AssetImporter.GetAtPath(path) as TextureImporter;
            if (imp != null)
            {
                bool cambio = false;
                if (normal && imp.textureType != TextureImporterType.NormalMap) { imp.textureType = TextureImporterType.NormalMap; cambio = true; }
                if (imp.maxTextureSize > 1024) { imp.maxTextureSize = 1024; cambio = true; }
                if (cambio) imp.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        // ------------------------------------------------------------------ AYUDANTES
        static string Limpio(string s) => new string(s.Select(c => char.IsLetterOrDigit(c) ? c : '_').ToArray());

        // Altura del piso en ese punto (rayo hacia abajo SOLO contra la casa).
        static float PisoReal(Vector3 p)
        {
            Physics.SyncTransforms();
            var casa = Buscar(CasaNombre);
            float mejor = float.NegativeInfinity;
            foreach (var h in Physics.RaycastAll(new Vector3(p.x, 1.5f, p.z), Vector3.down, 3f, ~0, QueryTriggerInteraction.Ignore))
            {
                if (casa != null && !h.collider.transform.IsChildOf(casa.transform)) continue;
                if (h.point.y < 1.2f && h.point.y > mejor) mejor = h.point.y;   // solo el piso del 1er piso
            }
            return float.IsNegativeInfinity(mejor) ? 0f : mejor + 0.002f;
        }

        static float Superficie(GameObject abajo, float x, float z, float tope)
        {
            Physics.SyncTransforms();
            float mejor = float.NegativeInfinity;
            foreach (var h in Physics.RaycastAll(new Vector3(x, tope + 0.5f, z), Vector3.down, 3f, ~0, QueryTriggerInteraction.Ignore))
                if (h.collider.transform.IsChildOf(abajo.transform) && h.point.y > mejor) mejor = h.point.y;
            return float.IsNegativeInfinity(mejor) ? tope + 0.002f : mejor + 0.002f;
        }

        // Primero entre los muebles de "3 Muebles" (hay varios objetos que se llaman "Mesa" en la escena).
        static GameObject BuscarMueble(string nombre)
        {
            var muebles = Buscar("Muebles_Casa");
            var t = muebles != null ? muebles.transform.Find(nombre) : null;
            return t != null ? t.gameObject : Buscar(nombre);
        }

        static Bounds Limites(GameObject go)
        {
            var rs = go.GetComponentsInChildren<Renderer>(true).Where(r => r.enabled && r.gameObject.activeInHierarchy).ToArray();
            if (rs.Length == 0) return new Bounds(go.transform.position, Vector3.zero);
            var b = rs[0].bounds;
            foreach (var r in rs) b.Encapsulate(r.bounds);
            return b;
        }

        static GameObject Buscar(string nombre) =>
            SceneManager.GetActiveScene().GetRootGameObjects()
                .SelectMany(g => g.GetComponentsInChildren<Transform>(true))
                .FirstOrDefault(t => t.name == nombre)?.gameObject;
    }
}
#endif
