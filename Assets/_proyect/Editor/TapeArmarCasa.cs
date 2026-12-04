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
    /// HERRAMIENTA DE EDITOR: arma la casa nueva en un par de clics.
    ///
    /// Va en: Assets/_proyect/Editor/TapeArmarCasa.cs  (la carpeta DEBE llamarse "Editor").
    /// Aparece en el menú de arriba: TAPE → ...
    ///
    ///  1) Texturas y materiales : normales como "Normal map", asigna Color/Normal a cada material
    ///                             (casa + muebles), vidrios transparentes. Solo toca ASSETS.
    ///  2) Casa                  : apaga las murallas viejas, une cada puerta en un solo objeto y abre
    ///                             2 puertas, rampa invisible en la escalera, reloj, ático, Mimic.
    ///  3) Muebles               : pone los muebles en sus piezas, apoyados en el piso y con collider.
    ///  TODO                     : 1 + 2 + 3.
    ///
    /// Se puede correr VARIAS VECES: usa posiciones fijas (no suma) y borra/rehace los muebles.
    /// Los cambios de la escena se deshacen con Ctrl+Z. No guarda la escena: guardas tú (Ctrl+S).
    /// Todas las posiciones están en coordenadas del MUNDO, calculadas para la casa en
    /// Position (-0.21, 0, 5.64), Rotation (0, -90, 0), Scale Factor 0.5 (como la dejaste en la v3.6).
    /// </summary>
    public static class TapeArmarCasa
    {
        // ------------------------------------------------------------------ RUTAS
        const string TexDir      = "Assets/_proyect/Materials/Nosotros/Texturas";
        const string CasaMatDir  = "Assets/_proyect/Materials/Nosotros/Casa";
        const string ObjMatDir   = "Assets/_proyect/Materials/Nosotros/Objetos";
        const string ObjFbxDir   = "Assets/_proyect/Prefabs/Nuestros/Objetos";
        const string CasaNombre  = "Cabana_Optimizada";

        // Smoothness para todo (madera vieja / cosas gastadas). El roughness NO se usa en URP Lit.
        const float Smooth = 0.15f;

        // Casa: nombre del material -> palabra clave de sus texturas (Material_Color_<clave>, Material_Normal_<clave>).
        static readonly Dictionary<string, string> CasaMats = new Dictionary<string, string>
        {
            // Texturas NUEVAS (Casa_*_Color / Casa_*_Normal). Los UV de la casa ahora están en metros.
            { "Madera exterior", "casapared" },
            { "Marco Ventanas",  "casamarco" },
            { "Puerta",          "casapuerta" },
            { "Puerta.2",        "casapuertamadera" },
            { "Piso",            "casapiso" },
            { "Escalera",        "casaescalera" },
            { "Techo",           "casatecho" },
        };

        // Cada textura de la casa cubre 2 x 2 m (1 UV = 1 m) -> tiling 0.5.
        const float CasaTiling = 0.5f;

        // Nombres de archivo que no calzan solos con su material.
        static readonly Dictionary<string, string> Alias = new Dictionary<string, string>
        {
            { "reproductorvhs", "rvhs" },
            { "caja",           "carton" },
            { "cajaopen",       "cartonopen" },
            { "libreria2",      "libreria" },
        };

        // ------------------------------------------------------------------ MENÚ
        [MenuItem("TAPE/TODO (1 + 2 + 3)", priority = 0)]
        static void Todo()
        {
            TexturasYMateriales();
            Casa();
            Muebles();
            Debug.Log("<b>[TAPE]</b> Listo todo. Revisa la escena y guarda con Ctrl+S.");
        }

        // ================================================================== 1) TEXTURAS Y MATERIALES
        [MenuItem("TAPE/1  Texturas y materiales", priority = 20)]
        static void TexturasYMateriales()
        {
            var texturas = CargarTexturas();

            // --- Casa: sus materiales ya están extraídos en Materials/Nosotros/Casa ---
            foreach (var par in CasaMats)
            {
                var mat = AssetDatabase.LoadAssetAtPath<Material>($"{CasaMatDir}/{par.Key}.mat");
                if (mat == null) { Debug.LogWarning($"[TAPE] No encontré el material de la casa '{par.Key}'."); continue; }
                texturas.TryGetValue(par.Value, out var set);
                AplicarLit(mat, set, par.Key);
                mat.SetTextureScale("_BaseMap", new Vector2(CasaTiling, CasaTiling));
                mat.SetTextureOffset("_BaseMap", Vector2.zero);
                // El techo no trae textura de color: gris oscuro (si no, queda blanco).
                if (set == null || set.color == null)
                {
                    mat.SetTexture("_BaseMap", null);
                    mat.SetColor("_BaseColor", new Color(0.22f, 0.2f, 0.19f));
                    EditorUtility.SetDirty(mat);
                }
            }

            var vidrio = AssetDatabase.LoadAssetAtPath<Material>($"{CasaMatDir}/Emision ventanas.mat");
            if (vidrio != null) HacerVidrio(vidrio);

            // --- Muebles: cada FBX trae sus materiales adentro; creamos uno editable por cada uno ---
            if (!AssetDatabase.IsValidFolder(ObjMatDir))
                AssetDatabase.CreateFolder(Path.GetDirectoryName(ObjMatDir).Replace('\\', '/'), Path.GetFileName(ObjMatDir));

            foreach (string guid in AssetDatabase.FindAssets("t:Model", new[] { ObjFbxDir }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var importer = AssetImporter.GetAtPath(path) as ModelImporter;
                if (importer == null) continue;

                string fbxKey = Clave(Path.GetFileNameWithoutExtension(path));
                var remaps = importer.GetExternalObjectMap();
                var internos = AssetDatabase.LoadAllAssetsAtPath(path).OfType<Material>().ToList();
                var nombres = new HashSet<string>(internos.Select(m => m.name));
                foreach (var r in remaps) if (r.Key.type == typeof(Material)) nombres.Add(r.Key.name);

                bool cambio = false;
                foreach (string matName in nombres)
                {
                    // ¿Ya tenía un material externo? Lo editamos. Si no, creamos uno nuevo.
                    var id = new AssetImporter.SourceAssetIdentifier(typeof(Material), matName);
                    Material mat = remaps.TryGetValue(id, out var obj) ? obj as Material : null;
                    if (mat == null)
                    {
                        string matPath = $"{ObjMatDir}/{Path.GetFileNameWithoutExtension(path)}_{Limpio(matName)}.mat";
                        mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
                        if (mat == null)
                        {
                            mat = new Material(LitShader());
                            var orig = internos.FirstOrDefault(m => m.name == matName);
                            if (orig != null && orig.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", orig.GetColor("_BaseColor"));
                            else if (orig != null && orig.HasProperty("_Color")) mat.SetColor("_BaseColor", orig.GetColor("_Color"));
                            AssetDatabase.CreateAsset(mat, matPath);
                        }
                        importer.AddRemap(id, mat);
                        cambio = true;
                    }

                    var set = Buscar(texturas, matName, fbxKey, nombres.Count == 1);
                    AplicarLit(mat, set, $"{Path.GetFileName(path)} / {matName}");
                    // Render Face: Both -> las tapas de cartón y piezas delgadas se ven por los dos lados.
                    mat.SetFloat("_Cull", 0f);
                    mat.doubleSidedGI = true;
                    EditorUtility.SetDirty(mat);
                }
                if (cambio) importer.SaveAndReimport();
            }

            AssetDatabase.SaveAssets();
            Debug.Log("<b>[TAPE]</b> 1) Texturas y materiales listos. Revisa arriba si algún material quedó SIN textura (amarillo).");
        }

        class TexSet { public Texture2D color, normal, ao; public string nombre; }

        // Lee todas las texturas de la carpeta, marca las normales y las agrupa por "clave".
        static Dictionary<string, TexSet> CargarTexturas()
        {
            var dic = new Dictionary<string, TexSet>();
            foreach (string guid in AssetDatabase.FindAssets("t:Texture2D", new[] { TexDir }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                string file = Path.GetFileNameWithoutExtension(path);
                string low = file.ToLowerInvariant();
                var imp = AssetImporter.GetAtPath(path) as TextureImporter;
                if (imp == null) continue;

                bool esNormal = low.Contains("normal");
                bool esRough  = low.Contains("rough");
                bool esAO     = low.Contains("_ao") || low.Contains("occlusion");

                // Importación: normales como Normal map; todo máximo 2048 (VR).
                bool reimport = false;
                if (esNormal && imp.textureType != TextureImporterType.NormalMap) { imp.textureType = TextureImporterType.NormalMap; reimport = true; }
                if (imp.maxTextureSize > 2048) { imp.maxTextureSize = 2048; reimport = true; }
                if (reimport) imp.SaveAndReimport();

                if (esRough) continue; // URP Lit no usa roughness: usamos el slider Smoothness.

                string key = Clave(file);
                if (!dic.TryGetValue(key, out var set)) dic[key] = set = new TexSet { nombre = key };
                var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
                // Si hay 2 texturas de color para la misma clave, se queda con la que diga "Material_".
                if (esNormal) { if (set.normal == null || low.StartsWith("material")) set.normal = tex; }
                else if (esAO) set.ao = tex;
                else if (set.color == null || low.StartsWith("material")) set.color = tex;
            }
            return dic;
        }

        // "Material_Color_Puerta_2" -> "puerta2" ; "Olla_Normal.001" -> "olla" ; "MAterial_Normal_Piso" -> "piso"
        static string Clave(string s)
        {
            s = s.ToLowerInvariant();
            s = System.Text.RegularExpressions.Regex.Replace(s, @"\.\d+$", "");
            foreach (var w in new[] { "material", "roughtness", "roughness", "normal", "color", "colo", "_ao", "occlusion" })
                s = s.Replace(w, "");
            s = new string(s.Where(char.IsLetterOrDigit).ToArray());
            return Alias.TryGetValue(s, out var a) ? a : s;
        }

        static string Limpio(string s) => new string(s.Select(c => char.IsLetterOrDigit(c) ? c : '_').ToArray());

        static TexSet Buscar(Dictionary<string, TexSet> dic, string matName, string fbxKey, bool unicoMaterial)
        {
            string k = Clave(matName);
            if (dic.TryGetValue(k, out var s)) return s;
            // La clave más larga que esté contenida en el nombre del material (ej. "manillarefri" en "ManillaRefri.001").
            var cand = dic.Keys.Where(x => x.Length >= 3 && (k.Contains(x) || (k.Length >= 3 && x.Contains(k))))
                               .OrderByDescending(x => x.Length).FirstOrDefault();
            if (cand != null) return dic[cand];
            // Si el FBX tiene un solo material, usamos el nombre del archivo (Radio.fbx -> "radio").
            // Si no, usamos el nombre del archivo (Radio.fbx -> "radio"), aunque tenga varios materiales.
            if (dic.TryGetValue(fbxKey, out s)) return s;
            return null;
        }

        static Shader LitShader() => Shader.Find("Universal Render Pipeline/Lit");

        static void AplicarLit(Material mat, TexSet set, string quien)
        {
            if (mat.shader != LitShader()) mat.shader = LitShader();
            mat.SetFloat("_Smoothness", Smooth);
            mat.SetFloat("_Metallic", 0f);

            if (set == null || (set.color == null && set.normal == null))
            {
                Debug.LogWarning($"[TAPE] '{quien}': no encontré texturas para este material (queda con su color).", mat);
                EditorUtility.SetDirty(mat);
                return;
            }
            if (set.color != null)
            {
                mat.SetTexture("_BaseMap", set.color);
                mat.SetTexture("_MainTex", set.color);
                mat.SetColor("_BaseColor", Color.white);
            }
            if (set.normal != null)
            {
                mat.SetTexture("_BumpMap", set.normal);
                mat.SetFloat("_BumpScale", 0.6f);   // más suave: con 1 se ve "plástico arrugado"
                mat.EnableKeyword("_NORMALMAP");
            }
            if (set.ao != null)
            {
                mat.SetTexture("_OcclusionMap", set.ao);
                mat.EnableKeyword("_OCCLUSIONMAP");
            }
            EditorUtility.SetDirty(mat);
            Debug.Log($"[TAPE] {quien}  ←  color:{(set.color ? set.color.name : "-")}  normal:{(set.normal ? set.normal.name : "-")}", mat);
        }

        // Vidrio oscuro semi-transparente, sin brillo propio (para que no se vean amarillos por dentro).
        static void HacerVidrio(Material m)
        {
            m.shader = LitShader();
            m.SetFloat("_Surface", 1f);           // Transparent
            m.SetFloat("_Blend", 0f);             // Alpha
            m.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            m.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_ZWrite", 0f);
            m.SetOverrideTag("RenderType", "Transparent");
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            m.SetColor("_BaseColor", new Color(0.12f, 0.15f, 0.2f, 0.3f));
            m.SetFloat("_Smoothness", 0.6f);
            m.SetColor("_EmissionColor", Color.black);
            m.DisableKeyword("_EMISSION");
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.EmissiveIsBlack;
            EditorUtility.SetDirty(m);
        }

        // ================================================================== 0) REPARAR MATERIALES DE LA CASA
        // Si la casa sale MAGENTA ("Missing (Material)"): le vuelve a poner a cada pieza su material
        // según su nombre. Si el .mat no existe, lo crea. Después corre "1 Texturas y materiales".
        [MenuItem("TAPE/0  Reparar materiales de la casa (si sale magenta)", priority = 19)]
        static void RepararMaterialesCasa()
        {
            var casa = Buscar(CasaNombre);
            if (casa == null) { Debug.LogError($"[TAPE] No encontré '{CasaNombre}' en la escena."); return; }

            if (!AssetDatabase.IsValidFolder(CasaMatDir))
                AssetDatabase.CreateFolder("Assets/_proyect/Materials/Nosotros", "Casa");

            // Nombre de la pieza -> material (sacado del FBX de la Marce).
            string MatDe(string n)
            {
                if (n.StartsWith("Cube.001")) return "Escalera";
                if (n.StartsWith("Madera puerta principal")) return "Puerta.2";
                if (n.StartsWith("Puerta principal")) return "Puerta";
                if (n.StartsWith("Marco") || n.StartsWith("Ventana")) return "Marco Ventanas";
                if (n.StartsWith("Vidrio")) return "Emision ventanas";
                if (n.StartsWith("Piso")) return "Piso";
                if (n == "Techo 1" || n == "Techo 4") return "Techo";
                if (n.StartsWith("Pared") || n.StartsWith("Techo")) return "Madera exterior";
                return null;
            }

            var cache = new Dictionary<string, Material>();
            Material Mat(string nombre)
            {
                if (cache.TryGetValue(nombre, out var m)) return m;
                string path = $"{CasaMatDir}/{nombre}.mat";
                m = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (m == null) { m = new Material(LitShader()); AssetDatabase.CreateAsset(m, path); Debug.Log($"[TAPE] Creé el material {path}"); }
                if (m.shader == null || m.shader.name.Contains("Error")) m.shader = LitShader();
                return cache[nombre] = m;
            }

            int cuenta = 0;
            foreach (var r in casa.GetComponentsInChildren<MeshRenderer>(true))
            {
                string nombre = MatDe(r.name);
                if (nombre == null) continue;
                Undo.RecordObject(r, "Reparar materiales");
                r.sharedMaterial = Mat(nombre);
                cuenta++;
            }

            // Que el FBX también los use (así no se pierden al reimportar).
            var fbx = AssetDatabase.GetAllAssetPaths().FirstOrDefault(pth => pth.EndsWith("/" + CasaNombre + ".fbx"));
            if (fbx != null && AssetImporter.GetAtPath(fbx) is ModelImporter mi)
            {
                foreach (string nombre in new[] { "Escalera", "Puerta.2", "Marco Ventanas", "Madera exterior", "Piso", "Puerta", "Techo", "Emision ventanas" })
                    mi.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), nombre), Mat(nombre));
                mi.SaveAndReimport();
            }

            AssetDatabase.SaveAssets();
            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
            Debug.Log($"<b>[TAPE]</b> 0) Materiales de la casa reasignados en {cuenta} piezas. Ahora corre '1 Texturas y materiales'.");
        }

        // ================================================================== 2) CASA
        [MenuItem("TAPE/2  Casa (murallas, puertas, escalera, reloj, ático, Mimic)", priority = 21)]
        static void Casa()
        {
            var casa = Buscar(CasaNombre);
            if (casa == null) { Debug.LogError($"[TAPE] No encontré '{CasaNombre}' en la escena."); return; }

            // --- Murallas viejas de Casa_Base (OJO: el bosque y el suelo se quedan) ---
            foreach (string n in new[] { "Muralla", "2do Floor", "Atic", "Rampa", "Rampa2" })
                foreach (var t in BuscarTodos(n, "Casa_Base"))
                {
                    Undo.RecordObject(t.gameObject, "Apagar casa vieja");
                    t.gameObject.SetActive(false);
                }

            // --- Puertas: cada puerta son 2 mallas (Puerta + Madera). Las unimos en un objeto vacío
            //     puesto en la BISAGRA, así rotar ese objeto abre la puerta completa. ---
            if (PrefabUtility.IsPartOfPrefabInstance(casa))
                PrefabUtility.UnpackPrefabInstance(PrefabUtility.GetOutermostPrefabInstanceRoot(casa),
                    PrefabUnpackMode.OutermostRoot, InteractionMode.UserAction);

            string[] sufijos = { "", ".001", ".002", ".003", ".004" };
            for (int i = 0; i < sufijos.Length; i++)
            {
                string pivotName = i == 0 ? "Puerta_Principal" : $"Puerta_{i}";
                var pivot = casa.transform.Find(pivotName);
                var hoja = Hijo(casa.transform, "Puerta principal" + sufijos[i]);
                var madera = Hijo(casa.transform, "Madera puerta principal" + sufijos[i]);
                if (pivot == null)
                {
                    if (hoja == null) continue;
                    var go = new GameObject(pivotName);
                    Undo.RegisterCreatedObjectUndo(go, "Unir puerta");
                    go.transform.SetParent(casa.transform, false);
                    go.transform.position = hoja.position;     // el origen de la puerta ya está en la bisagra
                    go.transform.rotation = casa.transform.rotation;
                    Undo.SetTransformParent(hoja, go.transform, "Unir puerta");
                    if (madera != null) Undo.SetTransformParent(madera, go.transform, "Unir puerta");
                    pivot = go.transform;
                }

                // Abrimos la principal y la de la pieza de la tele (hacia adentro). Las demás quedan cerradas.
                Undo.RecordObject(pivot, "Abrir puerta");
                float abierta = (i == 0 || i == 1) ? -100f : 0f;
                pivot.rotation = casa.transform.rotation * Quaternion.Euler(0f, abierta, 0f);
            }

            // --- Rampa invisible sobre la escalera (en VR los escalones a veces traban el movimiento) ---
            var rampa = Buscar("Rampa_Escalera");
            if (rampa == null)
            {
                rampa = new GameObject("Rampa_Escalera");
                Undo.RegisterCreatedObjectUndo(rampa, "Rampa");
                rampa.transform.SetParent(casa.transform, true);
                rampa.AddComponent<BoxCollider>();
            }
            Undo.RecordObject(rampa.transform, "Rampa");
            Vector3 abajo = new Vector3(-1.945f, 0f, 13.71f), arriba = new Vector3(-1.945f, 2.53f, 16.96f);   // escalera en el pasillo (detrás de la pieza de la tele)
            Vector3 dir = arriba - abajo;
            rampa.transform.position = (abajo + arriba) * 0.5f - Vector3.up * 0.03f;
            rampa.transform.rotation = Quaternion.LookRotation(dir.normalized, Vector3.up);
            rampa.transform.localScale = Vector3.one;
            var bc = rampa.GetComponent<BoxCollider>();
            bc.size = new Vector3(1.25f, 0.06f, dir.magnitude);
            bc.center = Vector3.zero;

            // --- Reloj: a la pared del fondo de la pieza de la tele ---
            Poner("Reloj", z: 13.92f);

            // --- Ático: el piso nuevo está a 2,5 m (antes 6 m) ---
            float pa = PisoAtico();   // altura REAL del piso del ático, medida en Unity
            Poner("Cinta_01", y: pa + 0.34f);
            Poner("Mesa_Cinta", y: pa + 0.15f);
            Poner("Pasos", y: pa + 0.25f);
            Poner("Pasos (1)", y: pa + 0.25f);
            Poner("Pasos (2)", y: pa + 0.25f);

            // --- Mimic ---
            Poner("Mimic_Entry", x: -0.8f, y: 0f, z: 6.6f);          // pasando la puerta principal
            Poner("Mimic_Ventana_Final", x: -2.4f, y: 0f, z: 4.6f, yaw: 15f); // afuera de la ventana delantera izq.

            // --- Símbolo ritual también en el ático (copia del del bosque) ---
            if (Buscar("Simbolo_Ritual_Atico") == null)
            {
                var orig = Buscar("Simbolo_Ritual");
                var presente = Buscar("Presente");
                if (orig != null && presente != null)
                {
                    var copia = Object.Instantiate(orig, presente.transform);
                    copia.name = "Simbolo_Ritual_Atico";
                    Undo.RegisterCreatedObjectUndo(copia, "Simbolo atico");
                    copia.transform.position = new Vector3(-0.5f, 2.58f, 12.6f);
                    copia.transform.localScale = orig.transform.lossyScale * 0.6f;
                    foreach (var c in copia.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(c); // sin trigger del ritual
                    foreach (var mb in copia.GetComponentsInChildren<MonoBehaviour>(true)) Object.DestroyImmediate(mb);
                }
            }

            Poner("Simbolo_Ritual_Atico", x: -0.3f, y: pa + 0.01f, z: 11.8f);   // justo sobre el piso del ático

            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
            Debug.Log("<b>[TAPE]</b> 2) Casa lista. Si una puerta abre hacia afuera, gira su 'Puerta_X' en Y para el otro lado.");
        }

        // ================================================================== 3) MUEBLES
        struct Mueble
        {
            public string fbx; public Vector3 pos; public float yaw; public string sobre;
            public Vector3 pared; public float paredCoord; public float tam;
            public Mueble(string f, float tam, float x, float y, float z, float yaw, string sobre = null, Vector3 pared = default, float paredCoord = 0)
            { fbx = f; this.tam = tam; pos = new Vector3(x, y, z); this.yaw = yaw; this.sobre = sobre; this.pared = pared; this.paredCoord = paredCoord; }
        }

        // Hacia dónde mira el frente del mueble de la tele y del reproductor (la tele mira hacia -X).
        // Si quedan de espaldas, cambia -90 por 90 y corre "3 Muebles" de nuevo.
        const float MuebleTvYaw = -90f;

        // tam = medida REAL del lado más largo del mueble, en metros (el script lo escala solo a ese tamaño).
        // Posiciones del MUNDO. y = altura del piso (0 = primer piso, 2.5 = ático).
        // "pared": hacia dónde está la pared para pegarlo (ej. Vector3.left = pared a la izquierda, en X = paredCoord).
        static readonly Mueble[] Lista =
        {
            // Living (entrando por la puerta)
            new Mueble("Libreria2",   1.8f, -4.6f, 0f,   7.4f,  90f, pared: Vector3.left,    paredCoord: -5.11f),
            new Mueble("Radio",       0.35f, -4.6f, 0f,  7.4f,  90f, sobre: "Libreria2"),
            // Cocina (pieza de atrás a la derecha)
            new Mueble("Refrigerador",1.8f, 4.85f, 0f, 17.2f, 180f, pared: Vector3.forward, paredCoord: 17.73f),
            new Mueble("Mesa",        1.2f, 3.6f, 0f,  14.8f,   0f),
            new Mueble("Tetera",      0.25f, 3.35f, 0f, 14.7f,  30f, sobre: "Mesa"),
            new Mueble("Olla",        0.3f, 3.9f, 0f,  15.0f,   0f, sobre: "Mesa"),
            // Ático
            new Mueble("Caja",        0.85f, -1.6f, 2.57f, 12.2f, 20f),
            new Mueble("CajaOpen",    0.85f, 0.8f, 2.57f, 16.4f, -15f),
        };

        [MenuItem("TAPE/3  Muebles", priority = 22)]
        static void Muebles()
        {
            var viejo = Buscar("Muebles_Casa");
            if (viejo != null) Undo.DestroyObjectImmediate(viejo);

            var root = new GameObject("Muebles_Casa");
            Undo.RegisterCreatedObjectUndo(root, "Muebles");
            var puestos = new Dictionary<string, GameObject>();

            foreach (var m in Lista)
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{ObjFbxDir}/{m.fbx}.fbx");
                if (prefab == null) { Debug.LogWarning($"[TAPE] No encontré {m.fbx}.fbx"); continue; }

                var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, root.transform);
                Undo.RegisterCreatedObjectUndo(go, "Mueble");
                go.name = m.fbx;
                go.transform.position = m.pos;
                go.transform.rotation = Quaternion.Euler(0f, m.yaw, 0f) * prefab.transform.rotation;

                // Tamaño real: escalamos para que su lado más largo mida "tam" metros.
                var b0 = Limites(go);
                float largo = Mathf.Max(b0.size.x, Mathf.Max(b0.size.y, b0.size.z));
                if (largo > 0.0001f && m.tam > 0f)
                    go.transform.localScale *= m.tam / largo;
                else
                    Debug.LogWarning($"[TAPE] {m.fbx} no tiene mallas visibles (¿el FBX viene vacío o apagado?).", go);

                // Apoyar en el piso (o encima de otro mueble).
                Vector3 donde = m.pos.y > 2f ? new Vector3(m.pos.x, PisoAtico(), m.pos.z) : m.pos;   // ático: altura real
                float piso = PisoReal(donde, go);
                if (m.sobre != null && puestos.TryGetValue(m.sobre, out var baseGo)) piso = Limites(baseGo).max.y;
                var b = Limites(go);
                go.transform.position += Vector3.up * (piso - b.min.y);

                // Pegar a la pared.
                if (m.pared != Vector3.zero)
                {
                    b = Limites(go);
                    Vector3 d = Vector3.zero;
                    if (m.pared.x < 0) d.x = (m.paredCoord + 0.02f) - b.min.x;
                    if (m.pared.x > 0) d.x = (m.paredCoord - 0.02f) - b.max.x;
                    if (m.pared.z < 0) d.z = (m.paredCoord + 0.02f) - b.min.z;
                    if (m.pared.z > 0) d.z = (m.paredCoord - 0.02f) - b.max.z;
                    go.transform.position += d;
                }

                // Collider por cada malla (son estáticos, no necesitan "convex").
                foreach (var mf in go.GetComponentsInChildren<MeshFilter>(true))
                    if (mf.GetComponent<Collider>() == null) mf.gameObject.AddComponent<MeshCollider>();

                b = Limites(go);
                if (b.size.y > b.size.x * 3f && b.size.y > b.size.z * 3f && m.tam < 1.5f)
                    Debug.LogWarning($"[TAPE] {m.fbx} quedó muy alto y delgado ({b.size}): puede venir ACOSTADO. Gíralo 90° en X.", go);
                puestos[m.fbx] = go;
            }

            // Pieza de la tele: el mueble de verdad (Mueble_TV.fbx) en vez de la caja gris "Mesa_vhs",
            // y el reproductor VHS (ReproductorVHS.fbx) donde va la cinta. La caja gris queda invisible
            // pero con su collider (la tele y el socket se siguen apoyando en ella: no se rompe nada).
            var mesaVhs = Buscar("Mesa_vhs");
            var muebleTvPrefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{ObjFbxDir}/Mueble_TV.fbx");
            if (mesaVhs != null && muebleTvPrefab != null)
            {
                var r0 = mesaVhs.GetComponent<Renderer>();
                if (r0 != null && !r0.enabled) r0.enabled = true;            // para medirla
                var bMesa = Limites(mesaVhs);
                var mueble = (GameObject)PrefabUtility.InstantiatePrefab(muebleTvPrefab, root.transform);
                Undo.RegisterCreatedObjectUndo(mueble, "Mueble TV");
                mueble.name = "Mueble_TV";
                mueble.transform.rotation = Quaternion.Euler(0f, MuebleTvYaw, 0f) * muebleTvPrefab.transform.rotation;
                var bm0 = Limites(mueble);
                if (bm0.size.y > 0.0001f) mueble.transform.localScale *= bMesa.size.y / bm0.size.y;   // misma altura que la mesa gris
                bm0 = Limites(mueble);
                mueble.transform.position += new Vector3(bMesa.center.x - bm0.center.x, bMesa.min.y - bm0.min.y, bMesa.center.z - bm0.center.z);
                if (r0 != null) { Undo.RecordObject(r0, "Mueble TV"); r0.enabled = false; }

                var socket = Buscar("SimpleSocket");
                var reproPrefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{ObjFbxDir}/ReproductorVHS.fbx");
                if (socket != null && reproPrefab != null)
                {
                    var repro = (GameObject)PrefabUtility.InstantiatePrefab(reproPrefab, root.transform);
                    Undo.RegisterCreatedObjectUndo(repro, "Reproductor");
                    repro.name = "ReproductorVHS";
                    // Rotación probada en Unity por Benja: (0, -90, 0) -> acostado y mirando hacia la tele.
                    repro.transform.rotation = Quaternion.Euler(0f, -90f, 0f);
                    var br = Limites(repro);
                    float largo0 = Mathf.Max(br.size.x, Mathf.Max(br.size.y, br.size.z));
                    if (largo0 > 0.0001f) repro.transform.localScale *= 0.42f / largo0;
                    br = Limites(repro);
                    Vector3 sp = socket.transform.position;
                    repro.transform.position += new Vector3(sp.x - br.center.x, bMesa.max.y - br.min.y, sp.z - br.center.z);
                    // sin collider: así no tapa el socket donde se mete la cinta
                }
            }

            // Ático: una mesa DE VERDAD (Mesa.fbx) donde estaba la caja gris "Mesa_Cinta", y la cinta encima.
            var mesaGris = Buscar("Mesa_Cinta");
            var mesaPrefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{ObjFbxDir}/Mesa.fbx");
            var cintaGo = Buscar("Cinta_01");
            if (mesaGris != null && mesaPrefab != null)
            {
                foreach (var c in mesaGris.GetComponentsInChildren<Collider>(true)) { Undo.RecordObject(c, "Mesa"); c.enabled = false; }
                var mesa = (GameObject)PrefabUtility.InstantiatePrefab(mesaPrefab, root.transform);
                Undo.RegisterCreatedObjectUndo(mesa, "Mesa atico");
                mesa.name = "Mesa_Atico";
                var g = mesaGris.transform.position;
                mesa.transform.position = new Vector3(g.x, PisoAtico(), g.z);
                mesa.transform.rotation = mesaPrefab.transform.rotation;
                var bm = Limites(mesa);
                float largo = Mathf.Max(bm.size.x, Mathf.Max(bm.size.y, bm.size.z));
                if (largo > 0.0001f) mesa.transform.localScale *= 1.2f / largo;
                bm = Limites(mesa);
                mesa.transform.position += Vector3.up * (PisoReal(new Vector3(g.x, PisoAtico(), g.z), mesa) - bm.min.y);
                foreach (var mf in mesa.GetComponentsInChildren<MeshFilter>(true))
                    if (mf.GetComponent<Collider>() == null) mf.gameObject.AddComponent<MeshCollider>();

                // La caja gris se esconde (no se borra: por si algún script la usa).
                foreach (var r in mesaGris.GetComponentsInChildren<Renderer>(true)) { Undo.RecordObject(r, "Mesa"); r.enabled = false; }
                foreach (var c in mesaGris.GetComponentsInChildren<Collider>(true)) { Undo.RecordObject(c, "Mesa"); c.enabled = false; }

                // La cinta, apoyada arriba de la mesa nueva.
                if (cintaGo != null)
                {
                    float tope = Limites(mesa).max.y;
                    var bc2 = Limites(cintaGo);
                    Undo.RecordObject(cintaGo.transform, "Cinta");
                    cintaGo.transform.position += Vector3.up * (tope + 0.005f - bc2.min.y);
                }
            }

            // La cinta: el modelo VHS como "piel" de Cinta_01 (mismo tamaño; el agarre VR sigue igual).
            var cinta = Buscar("Cinta_01");
            var vhsPrefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{ObjFbxDir}/VHS.fbx");
            if (cinta != null && vhsPrefab != null && cinta.transform.Find("VHS_Modelo") == null)
            {
                var r = cinta.GetComponent<MeshRenderer>();
                var objetivo = r != null ? r.bounds : new Bounds(cinta.transform.position, Vector3.one * 0.19f);
                var vhs = (GameObject)PrefabUtility.InstantiatePrefab(vhsPrefab);
                Undo.RegisterCreatedObjectUndo(vhs, "VHS");
                vhs.name = "VHS_Modelo";
                vhs.transform.rotation = cinta.transform.rotation * vhsPrefab.transform.rotation;
                var bv = Limites(vhs);
                float k = Mathf.Max(objetivo.size.x, objetivo.size.z) / Mathf.Max(0.0001f, Mathf.Max(bv.size.x, bv.size.z));
                vhs.transform.localScale *= k;
                vhs.transform.position += objetivo.center - Limites(vhs).center;
                Undo.SetTransformParent(vhs.transform, cinta.transform, "VHS");
                if (r != null) { Undo.RecordObject(r, "VHS"); r.enabled = false; }
            }

            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
            Debug.Log("<b>[TAPE]</b> 3) Muebles puestos en 'Muebles_Casa'. Si alguno queda mirando a la pared, gíralo 180° en Y.");
        }

        // ================================================================== AYUDANTES
        // Altura del piso del ático MEDIDA en Unity (la parte más alta de "Piso.001"), así no dependemos de números a mano.
        static float PisoAtico()
        {
            var casa = Buscar(CasaNombre);
            var piso = casa != null ? Hijo(casa.transform, "Piso.001") : null;
            var r = piso != null ? piso.GetComponent<Renderer>() : null;
            if (r == null) { Debug.LogWarning("[TAPE] No encontré 'Piso.001': uso 2.57 m."); return 2.57f; }
            float y = r.bounds.max.y;
            Debug.Log($"[TAPE] Piso del ático medido en Unity: {y:0.000} m (alto del piso: {r.bounds.size.y:0.000} m)");
            return y;
        }

        // Altura REAL del piso en ese punto (tira un rayo hacia abajo contra los colliders de la casa).
        // El piso del ático no está 100% plano (viene un poquito inclinado), por eso no basta con 2.5.
        static float PisoReal(Vector3 p, GameObject ignorar)
        {
            Physics.SyncTransforms();
            var hits = Physics.RaycastAll(new Vector3(p.x, p.y + 1.2f, p.z), Vector3.down, 2.4f, ~0, QueryTriggerInteraction.Ignore);
            float mejor = float.NegativeInfinity;
            foreach (var h in hits)
            {
                if (ignorar != null && h.collider.transform.IsChildOf(ignorar.transform)) continue;
                // Solo vale el piso de la casa (antes chocaba con la caja gris "Mesa_Cinta" y la mesa quedaba flotando).
                var casaGo = Buscar(CasaNombre);
                if (casaGo != null && !h.collider.transform.IsChildOf(casaGo.transform)) continue;
                if (h.point.y > mejor) mejor = h.point.y;
            }
            return float.IsNegativeInfinity(mejor) ? p.y : mejor + 0.005f;
        }


        static Bounds Limites(GameObject go)
        {
            // Solo renderers prendidos (uno apagado puede dar límites falsos en el 0,0,0).
            var rs = go.GetComponentsInChildren<Renderer>(true).Where(r => r.enabled && r.gameObject.activeInHierarchy).ToArray();
            if (rs.Length == 0) return new Bounds(go.transform.position, Vector3.zero);
            var b = rs[0].bounds;
            foreach (var r in rs) b.Encapsulate(r.bounds);
            return b;
        }

        // Busca en TODA la escena, incluso objetos apagados.
        static IEnumerable<Transform> Todos() =>
            SceneManager.GetActiveScene().GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<Transform>(true));

        static GameObject Buscar(string nombre) => Todos().FirstOrDefault(t => t.name == nombre)?.gameObject;

        static IEnumerable<Transform> BuscarTodos(string nombre, string dentroDe) =>
            Todos().Where(t => t.name == nombre && t.root.name == dentroDe).ToList();

        static Transform Hijo(Transform raiz, string nombre) =>
            raiz.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == nombre);

        // Cambia solo los ejes que le pases (posición del MUNDO). yaw = rotación Y del mundo.
        static void Poner(string nombre, float? x = null, float? y = null, float? z = null, float? yaw = null)
        {
            var go = Buscar(nombre);
            if (go == null) { Debug.LogWarning($"[TAPE] No encontré '{nombre}'."); return; }
            Undo.RecordObject(go.transform, "Mover " + nombre);
            var p = go.transform.position;
            go.transform.position = new Vector3(x ?? p.x, y ?? p.y, z ?? p.z);
            if (yaw.HasValue)
            {
                var e = go.transform.eulerAngles;
                go.transform.rotation = Quaternion.Euler(e.x, yaw.Value, e.z);
            }
        }
    }
}
#endif
