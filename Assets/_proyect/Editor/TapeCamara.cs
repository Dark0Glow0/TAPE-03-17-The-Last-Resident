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
    /// TAPE → 9 Cámara VHS con el modelo (Camara.fbx)
    /// A las 2 cámaras de la escena (la del pasado "CamaraVHS" sobre la mesita, y la del presente "CamaraVHS_present")
    /// les pone el modelo Camara.fbx como "piel":
    ///  - Lo gira solo para que el LENTE del modelo apunte para el mismo lado que el lente de antes (lo que graba).
    ///  - Lo escala a tamaño de cámara de mano y lo apoya donde estaba (sobre la mesita, no flota ni se entierra).
    ///  - Esconde los cubos grises (Cuerpo, Lente, agarre) pero NO los borra: siguen los scripts y el agarre VR.
    ///  - El collider (Cuerpo) se ajusta al tamaño del modelo nuevo -> se agarra y se apoya bien.
    ///  - La pantallita (Pantalla_canvas) se pega y se ESTIRA sobre la pantalla abierta del modelo (la cara inclinada
    ///    que mira hacia atrás, hacia ti), y la cámara que graba queda justo delante del lente.
    ///  - Se agarra SOLO con la mano izquierda (SoloManoIzquierda), tomada de la correa: el lente apunta adelante
    ///    y la pantallita queda mirándote, como las cámaras VHS de antes.
    /// Se puede correr las veces que quieras (rehace solo "Camara_Modelo").
    /// </summary>
    public static class TapeCamara
    {
        const string ModeloNombre = "Camara";            // Camara.fbx (se busca en Assets/_proyect)
        const float LargoCamara = 0.20f;                  // largo de la cámara (de atrás hasta la punta del lente), en metros
        static readonly string[] Camaras = { "CamaraVHS", "CamaraVHS_present" };
        static readonly string[] CubosViejos = { "Cuerpo", "Lente", "agarre" };

        [MenuItem("TAPE/9  Cámara VHS con el modelo", priority = 44)]
        static void PonerModelo()
        {
            if (!TapeProteger.Ok("9 Cámara VHS", "Camara_Modelo")) return;

            string path = AssetDatabase.FindAssets(ModeloNombre + " t:Model", new[] { "Assets/_proyect" })
                .Select(AssetDatabase.GUIDToAssetPath)
                .FirstOrDefault(p => Path.GetFileNameWithoutExtension(p) == ModeloNombre);
            var prefab = path != null ? AssetDatabase.LoadAssetAtPath<GameObject>(path) : null;
            if (prefab == null) { Debug.LogWarning("[TAPE] No encontré Camara.fbx dentro de Assets/_proyect."); return; }

            Materiales(path);
            prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);   // recargar: los materiales cambiaron el FBX

            int n = 0;
            foreach (string nombre in Camaras)
            {
                var cam = Buscar(nombre);
                if (cam == null) { Debug.LogWarning($"[TAPE] No encontré '{nombre}'."); continue; }
                if (Armar(cam, prefab)) n++;
            }
            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
            Debug.Log($"<b>[TAPE]</b> 9) Modelo de cámara puesto en {n} cámara(s). Si el lente queda mirando al revés, " +
                      "gira 'Camara_Modelo' 180° en Y. Guarda con Ctrl+S.");
        }

        static bool Armar(GameObject cam, GameObject prefab)
        {
            var raiz = cam.transform;

            // Rehacer: borrar el modelo anterior.
            var viejo = raiz.Find("Camara_Modelo");
            if (viejo != null) Undo.DestroyObjectImmediate(viejo.gameObject);

            var cuerpo = raiz.Find("Cuerpo");
            var lente = raiz.Find("Lente");
            if (cuerpo == null) { Debug.LogWarning($"[TAPE] '{cam.name}' no tiene 'Cuerpo'.", cam); return false; }

            // Hacia dónde graba la cámara (en el espacio de la cámara): del cuerpo al lente. Normalmente +Z.
            Vector3 haciaLente = lente != null ? lente.localPosition - cuerpo.localPosition : Vector3.forward;
            haciaLente.y = 0f;
            haciaLente = haciaLente.sqrMagnitude > 1e-6f ? haciaLente.normalized : Vector3.forward;
            // v4.3: redondear a un eje (±X o ±Z). Al correr el menú por 2ª vez el lente ya estaba corrido a un lado
            // y la dirección salía chueca (~17°): la cámara quedaba GIGANTE (50 cm) y el agarre girado.
            haciaLente = Mathf.Abs(haciaLente.x) > Mathf.Abs(haciaLente.z)
                ? new Vector3(Mathf.Sign(haciaLente.x), 0f, 0f)
                : new Vector3(0f, 0f, Mathf.Sign(haciaLente.z));

            // Dónde estaba el cuerpo (se mide con las mallas: funciona aunque la cámara esté apagada).
            Bounds bCuerpo = LimitesLocales(raiz, cuerpo.gameObject);

            // ---- 1) Crear el modelo como hijo ----
            var modelo = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            Undo.RegisterCreatedObjectUndo(modelo, "Camara");
            modelo.name = "Camara_Modelo";
            modelo.transform.SetParent(raiz, false);
            modelo.transform.localRotation = prefab.transform.localRotation;
            modelo.transform.localPosition = Vector3.zero;
            modelo.transform.localScale = prefab.transform.localScale;
            modelo.layer = cam.layer;
            foreach (var t in modelo.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = cam.layer;

            // Si el FBX trae más cosas aparte de la cámara (ej. "cosasahorasi" con la LLAVE y el CANDADO),
            // se APAGAN dentro del modelo: solo quedan las piezas con material "Camara" o "LenteCamara".
            foreach (var r in modelo.GetComponentsInChildren<MeshRenderer>(true))
                if (!EsDeCamara(r))
                {
                    r.gameObject.SetActive(false);
                    Debug.Log($"[TAPE] {cam.name}: apagué '{r.name}' dentro del modelo (no es parte de la cámara).", r);
                }

            // ---- 2) Girar: que el lente del modelo apunte hacia "haciaLente" ----
            Bounds bm = LimitesLocales(raiz, modelo);
            var lenteModelo = modelo.GetComponentsInChildren<MeshRenderer>(true).Where(r => r.gameObject.activeSelf).FirstOrDefault(EsLente);
            if (lenteModelo != null)
            {
                Vector3 dir = LimitesLocales(raiz, lenteModelo.gameObject).center - bm.center;
                dir.y = 0f;
                if (dir.sqrMagnitude > 1e-8f)
                {
                    float giro = Vector3.SignedAngle(dir.normalized, haciaLente, Vector3.up);
                    giro = Mathf.Round(giro / 90f) * 90f;   // el modelo viene "derecho": giros de a 90°
                    modelo.transform.localRotation = Quaternion.AngleAxis(giro, Vector3.up) * modelo.transform.localRotation;
                }
            }
            else Debug.LogWarning("[TAPE] No encontré el lente del modelo (material 'LenteCamara'). Revisa el giro a mano.", modelo);

            // ---- 3) Escalar a tamaño de cámara de mano (largo en la dirección del lente) ----
            bm = LimitesLocales(raiz, modelo);
            float largo = Mathf.Abs(Vector3.Dot(bm.size, haciaLente));
            if (largo > 1e-6f) modelo.transform.localScale *= LargoCamara / largo;

            // ---- 4) Ponerlo donde estaba el cuerpo, apoyado abajo (sobre la mesita) ----
            bm = LimitesLocales(raiz, modelo);
            modelo.transform.localPosition += new Vector3(bCuerpo.center.x - bm.center.x,
                                                          bCuerpo.min.y - bm.min.y,
                                                          bCuerpo.center.z - bm.center.z);
            bm = LimitesLocales(raiz, modelo);

            // ---- 5) Esconder los cubos grises (sin borrarlos) ----
            foreach (string n in CubosViejos)
            {
                var t = raiz.Find(n);
                if (t == null) continue;
                foreach (var r in t.GetComponents<Renderer>()) { Undo.RecordObject(r, "Camara"); r.enabled = false; }
            }

            // ---- 6) El collider (el cubo "Cuerpo") toma el tamaño del modelo: se agarra y se apoya bien ----
            // Cuerpo es un cubo de 1x1x1 -> su escala = su tamaño.
            Undo.RecordObject(cuerpo, "Camara");
            cuerpo.localRotation = Quaternion.identity;
            cuerpo.localPosition = bm.center;
            cuerpo.localScale = bm.size;

            // ---- 7) La pantallita: pegada y estirada sobre la pantalla del modelo ----
            var pantalla = raiz.Find("Pantalla_canvas") as RectTransform;
            var cuerpoModelo = modelo.GetComponentsInChildren<MeshFilter>(true).Where(mf => mf.gameObject.activeSelf)
                .FirstOrDefault(mf => mf.GetComponent<MeshRenderer>() != null && !EsLente(mf.GetComponent<MeshRenderer>()));
            Vector3 centroPantalla = bm.center;
            if (pantalla != null && cuerpoModelo != null && BuscarPantalla(raiz, cuerpoModelo, -haciaLente,
                    out Vector3 centro, out Vector3 normal, out float ancho, out float alto))
            {
                centroPantalla = centro;
                Undo.RecordObject(pantalla, "Camara");
                // Un canvas en el mundo se ve desde su lado -Z: su "adelante" va hacia ADENTRO de la pantalla.
                pantalla.localRotation = Quaternion.LookRotation(-normal, Vector3.up);
                pantalla.localPosition = centro + normal * 0.0015f;   // apenas afuera (sin parpadeo con el modelo)
                // Estirar: mismo zoom, pero el tamaño del canvas calza con la pantalla del modelo (llena todo).
                float zoom = alto / Mathf.Max(1f, pantalla.sizeDelta.y);
                pantalla.localScale = Vector3.one * zoom;
                pantalla.sizeDelta = new Vector2(ancho / zoom, pantalla.sizeDelta.y);
                Debug.Log($"[TAPE] {cam.name}: pantallita {ancho * 100f:0.0} x {alto * 100f:0.0} cm sobre la pantalla del modelo.", pantalla);
            }
            else if (pantalla != null)
                Debug.LogWarning($"[TAPE] {cam.name}: no encontré la pantalla en el modelo; la pantallita quedó donde estaba.", pantalla);

            // ---- 7b) Agarre: mano IZQUIERDA en la correa (el lado contrario a la pantalla) ----
            var agarre = raiz.Find("agarre");
            if (agarre != null)
            {
                Vector3 lado = Vector3.Cross(Vector3.up, haciaLente);            // derecha de la cámara
                float ladoPantalla = Mathf.Sign(Vector3.Dot(centroPantalla - bm.center, lado));
                if (ladoPantalla == 0f) ladoPantalla = 1f;
                // La correa es lo que más sobresale por ese lado: ahí va la mano.
                Vector3 pos = bm.center;
                float borde = ladoPantalla > 0 ? Vector3.Dot(bm.min, lado) : Vector3.Dot(bm.max, lado);
                pos += lado * (borde - Vector3.Dot(bm.center, lado));
                Undo.RecordObject(agarre, "Camara");
                agarre.localPosition = pos;
                agarre.localRotation = Quaternion.LookRotation(haciaLente, Vector3.up);   // lente hacia adelante de la mano
            }

            // ---- 7c) Solo la mano izquierda la puede tomar ----
            if (cam.GetComponent<Tape0317.Interaction.SoloManoIzquierda>() == null && cam.GetComponent<UnityEngine.XR.Interaction.Toolkit.Interactables.XRBaseInteractable>() != null)
                Undo.AddComponent<Tape0317.Interaction.SoloManoIzquierda>(cam);

            // ---- 8) La cámara que graba: justo delante del lente del modelo ----
            var cc = cam.GetComponentsInChildren<Component>(true).FirstOrDefault(c => c != null && c.GetType().Name == "VHSCamcorder");
            Camera lensCam = null;
            if (cc != null) lensCam = new SerializedObject(cc).FindProperty("lensCamera")?.objectReferenceValue as Camera;
            if (lensCam == null) lensCam = cam.GetComponentsInChildren<Camera>(true).FirstOrDefault();
            if (lensCam != null && lensCam.transform.IsChildOf(raiz))
            {
                Vector3 centroLente = lenteModelo != null ? LimitesLocales(raiz, lenteModelo.gameObject).center : bm.center;
                Vector3 frente = bm.center + Vector3.Scale(bm.extents, haciaLente) + haciaLente * 0.01f;
                Vector3 pos = centroLente;
                if (Mathf.Abs(haciaLente.z) > Mathf.Abs(haciaLente.x)) pos.z = frente.z; else pos.x = frente.x;
                Undo.RecordObject(lensCam.transform, "Camara");
                lensCam.transform.position = raiz.TransformPoint(pos);
                Undo.RecordObject(lensCam, "Camara");
                lensCam.nearClipPlane = Mathf.Min(lensCam.nearClipPlane, 0.02f);
            }

            Debug.Log($"[TAPE] {cam.name}: modelo puesto ({bm.size.x:0.00} x {bm.size.y:0.00} x {bm.size.z:0.00} m).", modelo);
            return true;
        }

        // Busca la pantalla del modelo: la cara plana más grande que está INCLINADA (no alineada con la caja)
        // y que mira hacia atrás (hacia el jugador). Devuelve su centro, hacia dónde mira y su tamaño (todo en el espacio de raiz).
        static bool BuscarPantalla(Transform raiz, MeshFilter mf, Vector3 haciaAtras,
                                   out Vector3 centro, out Vector3 normal, out float ancho, out float alto)
        {
            centro = normal = Vector3.zero; ancho = alto = 0f;
            var mesh = mf.sharedMesh;
            if (mesh == null || !mesh.isReadable && !Application.isEditor) return false;
            Matrix4x4 m = raiz.worldToLocalMatrix * mf.transform.localToWorldMatrix;
            var v = mesh.vertices; var tris = mesh.triangles;

            var grupos = new Dictionary<(Vector3Int, int), (float area, List<Vector3> pts, Vector3 n)>();
            for (int i = 0; i < tris.Length; i += 3)
            {
                Vector3 a = m.MultiplyPoint3x4(v[tris[i]]), b = m.MultiplyPoint3x4(v[tris[i + 1]]), c = m.MultiplyPoint3x4(v[tris[i + 2]]);
                Vector3 cr = Vector3.Cross(b - a, c - a);
                float area = cr.magnitude * 0.5f;
                if (area < 1e-9f) continue;
                Vector3 n = cr.normalized;
                if (Mathf.Abs(n.y) > 0.2f) continue;                                  // pantalla vertical
                if (Vector3.Dot(n, haciaAtras) < 0.2f) continue;                      // que mire hacia atrás (a ti), derecha o inclinada
                var key = (Vector3Int.RoundToInt(n * 20f), Mathf.RoundToInt(Vector3.Dot(n, a) * 1000f));
                if (!grupos.TryGetValue(key, out var g)) g = (0f, new List<Vector3>(), n);
                g.area += area; g.pts.Add(a); g.pts.Add(b); g.pts.Add(c);
                grupos[key] = g;
            }
            if (grupos.Count == 0) return false;

            // Caras grandes que miran atrás: la de atrás del cuerpo y la pantalla. La pantalla es la que está
            // MÁS ADELANTE (más cerca del lente): queda en el panel abierto al lado, no en la espalda de la cámara.
            float mayor = grupos.Values.Max(g => g.area);
            var mejor = grupos.Values
                .Where(g => g.area >= mayor * 0.3f)
                .OrderBy(g => g.pts.Average(p => Vector3.Dot(p, haciaAtras)))
                .First();
            normal = mejor.n;
            Vector3 derecha = Vector3.Cross(Vector3.up, normal).normalized;
            float minX = float.MaxValue, maxX = float.MinValue, minY = float.MaxValue, maxY = float.MinValue;
            foreach (var p in mejor.pts)
            {
                float px = Vector3.Dot(p, derecha), py = p.y;
                minX = Mathf.Min(minX, px); maxX = Mathf.Max(maxX, px);
                minY = Mathf.Min(minY, py); maxY = Mathf.Max(maxY, py);
            }
            ancho = maxX - minX; alto = maxY - minY;
            float d = Vector3.Dot(mejor.pts[0], normal);
            centro = derecha * ((minX + maxX) * 0.5f) + Vector3.up * ((minY + maxY) * 0.5f) + normal * d;
            return ancho > 0.01f && alto > 0.01f;
        }

        static bool EsDeCamara(MeshRenderer r) =>
            r.sharedMaterials.Any(m => m != null && m.name.ToLowerInvariant().Contains("camara"));

        static bool EsLente(MeshRenderer r) =>
            r.sharedMaterials.Any(m => m != null && m.name.ToLowerInvariant().Contains("lente")) ||
            r.name.ToLowerInvariant().Contains("cylinder");

        // ------------------------------------------------------------------ MATERIALES
        // El FBX trae 2 materiales: "Camara" (cuerpo) y "LenteCamara". Las texturas venían en "Camara.fbm" (no llegaron).
        // Si las metes al proyecto (CuerpoCamara_Base_Color, LenteCamara_Base_Color...) se ponen solas; si no, colores.
        static void Materiales(string fbxPath)
        {
            var imp = AssetImporter.GetAtPath(fbxPath) as ModelImporter;
            if (imp == null) return;
            var lit = Shader.Find("Universal Render Pipeline/Lit");
            string dir = Path.GetDirectoryName(fbxPath).Replace('\\', '/');
            string matDir = dir + "/Materiales";
            if (!AssetDatabase.IsValidFolder(matDir)) AssetDatabase.CreateFolder(dir, "Materiales");

            var datos = new Dictionary<string, (string col, string metal, Color color, float metalico, float liso)>
            {
                { "Camara",      ("CuerpoCamara_Base_Color", "Material_001_Metallic", new Color(0.12f, 0.12f, 0.13f), 0.2f, 0.35f) },
                { "LenteCamara", ("LenteCamara_Base_Color",  "LenteCamara_Metallic",  new Color(0.03f, 0.03f, 0.04f), 0.6f, 0.85f) },
            };

            var remaps = imp.GetExternalObjectMap();
            var internos = AssetDatabase.LoadAllAssetsAtPath(fbxPath).OfType<Material>().Select(m => m.name).ToList();
            foreach (var r in remaps) if (r.Key.type == typeof(Material) && !internos.Contains(r.Key.name)) internos.Add(r.Key.name);

            bool cambio = false;
            foreach (string nombre in internos.Distinct())
            {
                if (!datos.TryGetValue(nombre, out var d)) continue;
                string matPath = $"{matDir}/{nombre}.mat";
                var mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
                if (mat == null) { mat = new Material(lit); AssetDatabase.CreateAsset(mat, matPath); }

                var col = Textura(d.col);
                if (col != null) { mat.SetTexture("_BaseMap", col); mat.SetColor("_BaseColor", Color.white); }
                else mat.SetColor("_BaseColor", d.color);
                var met = Textura(d.metal);
                if (met != null) { mat.SetTexture("_MetallicGlossMap", met); mat.EnableKeyword("_METALLICSPECGLOSSMAP"); }
                mat.SetFloat("_Metallic", d.metalico);
                mat.SetFloat("_Smoothness", d.liso);
                EditorUtility.SetDirty(mat);

                var id = new AssetImporter.SourceAssetIdentifier(typeof(Material), nombre);
                if (!remaps.TryGetValue(id, out var actual) || actual != mat) { imp.AddRemap(id, mat); cambio = true; }
                Debug.Log($"[TAPE] Camara.fbx / {nombre} ← {(col != null ? col.name : "sin textura (color)")}", mat);
            }
            if (cambio) imp.SaveAndReimport();
            AssetDatabase.SaveAssets();
        }

        static Texture2D Textura(string nombre)
        {
            // Blender a veces las nombra con espacios ("CuerpoCamara Base Color"): se comparan sin espacios ni guiones bajos.
            string Norm(string x) => x.Replace(" ", "").Replace("_", "").ToLowerInvariant();
            string buscado = Norm(nombre);
            string p = AssetDatabase.FindAssets("t:Texture2D", new[] { "Assets/_proyect" })
                .Select(AssetDatabase.GUIDToAssetPath)
                .FirstOrDefault(x => Norm(Path.GetFileNameWithoutExtension(x)).StartsWith(buscado));
            return p != null ? AssetDatabase.LoadAssetAtPath<Texture2D>(p) : null;
        }

        // ------------------------------------------------------------------ AYUDANTES
        // Límites de las mallas de "go" medidos en el espacio de "raiz" (sirve con objetos apagados).
        static Bounds LimitesLocales(Transform raiz, GameObject go)
        {
            bool hay = false; Bounds b = default;
            foreach (var mf in go.GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf.sharedMesh == null || !mf.gameObject.activeSelf) continue;   // piezas apagadas no cuentan
                var mb = mf.sharedMesh.bounds;
                Matrix4x4 m = raiz.worldToLocalMatrix * mf.transform.localToWorldMatrix;
                for (int i = 0; i < 8; i++)
                {
                    var c = mb.center + Vector3.Scale(mb.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                    var p = m.MultiplyPoint3x4(c);
                    if (!hay) { b = new Bounds(p, Vector3.zero); hay = true; } else b.Encapsulate(p);
                }
            }
            return hay ? b : new Bounds(Vector3.zero, Vector3.zero);
        }

        static GameObject Buscar(string nombre) =>
            SceneManager.GetActiveScene().GetRootGameObjects()
                .SelectMany(g => g.GetComponentsInChildren<Transform>(true))
                .FirstOrDefault(t => t.name == nombre)?.gameObject;
    }
}
#endif
