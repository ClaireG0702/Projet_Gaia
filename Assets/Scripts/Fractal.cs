using System.Collections.Generic;
using UnityEngine;

/**
 * Génère et affiche un flocon de Koch dans une texture Unity.
 */
[RequireComponent(typeof(Renderer))]
public class Fractal : MonoBehaviour
{
    [Header("Paramètres")]
    /**
     * Nombre de subdivisions récursives appliquées aux côtés du triangle.
     */
    [SerializeField, Range(0, 4)] private int iterations = 2;

    [Header("Couleurs")]
    /**
     * Couleur affichée en dehors du flocon.
     */
    [SerializeField] private Color backgroundColor = new Color(0.005f, 0.015f, 0.06f);
    /**
     * Couleur des traits du flocon.
     */
    [SerializeField] private Color snowColor = new Color(0.45f, 0.85f, 1f);

    private const float Radius = 0.82f;
    private const float LineWidth = 0.015f;
    private const int Resolution = 192;

    private Texture2D texture;
    private Renderer targetRenderer;

    /**
     * Génère le flocon au chargement du composant.
     */
    private void Awake()
    {
        targetRenderer = GetComponent<Renderer>();
        GenerateFractal();
    }

    /**
     * Limite le nombre d'itérations aux valeurs supportées.
     */
    private void OnValidate()
    {
        iterations = Mathf.Clamp(iterations, 0, 4);

        if (Application.isPlaying)
        {
            GenerateFractal();
        }
    }

    /**
     * Libère la texture créée par le générateur.
     */
    private void OnDestroy()
    {
        if (texture != null)
        {
            Destroy(texture);
        }
    }

    [ContextMenu("Générer le flocon de Koch")]
    /**
     * Génère la texture et l'applique au Renderer de l'objet.
     */
    public void GenerateFractal()
    {
        if (targetRenderer == null)
        {
            targetRenderer = GetComponent<Renderer>();
        }

        if (targetRenderer == null)
        {
            Debug.LogWarning("La fractale nécessite un Renderer sur le même GameObject.", this);
            return;
        }

        if (texture != null)
        {
            Destroy(texture);
        }

        texture = new Texture2D(Resolution, Resolution, TextureFormat.RGBA32, false)
        {
            name = "KochSnowflake",
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp
        };

        List<Segment> segments = BuildKochSnowflake();
        Color[] pixels = new Color[Resolution * Resolution];

        for (int y = 0; y < Resolution; y++)
        {
            for (int x = 0; x < Resolution; x++)
            {
                Vector2 point = new Vector2(
                    (x / (Resolution - 1f) - 0.5f) * 2f,
                    (y / (Resolution - 1f) - 0.5f) * 2f);

                float distance = FindNearestDistance(point, segments);
                float intensity = Mathf.SmoothStep(
                    1f,
                    0f,
                    Mathf.InverseLerp(LineWidth * 0.45f, LineWidth, distance));
                pixels[y * Resolution + x] = Color.Lerp(
                    backgroundColor,
                    snowColor,
                    intensity);
            }
        }

        texture.SetPixels(pixels);
        texture.Apply();

        Material material = targetRenderer.sharedMaterial;
        Shader unlitShader = Shader.Find("Universal Render Pipeline/Unlit");
        if (unlitShader == null)
        {
            unlitShader = Shader.Find("Unlit/Texture");
        }

        if (material == null)
        {
            Shader fallbackShader = unlitShader;
            if (fallbackShader == null)
            {
                fallbackShader = Shader.Find("Sprites/Default");
            }

            if (fallbackShader == null)
            {
                Debug.LogError("Aucun shader compatible n'a été trouvé pour afficher la fractale.", this);
                Destroy(texture);
                texture = null;
                return;
            }

            material = new Material(fallbackShader);
            targetRenderer.sharedMaterial = material;
        }
        else if (unlitShader != null)
        {
            material.shader = unlitShader;
        }

        material.mainTexture = texture;
    }

    /**
     * Construit les quatre côtés du carré de Koch.
     */
    private List<Segment> BuildKochSnowflake()
    {
        Vector2 topLeft = new Vector2(-Radius, Radius);
        Vector2 topRight = new Vector2(Radius, Radius);
        Vector2 bottomRight = new Vector2(Radius, -Radius);
        Vector2 bottomLeft = new Vector2(-Radius, -Radius);
        List<Segment> segments = new List<Segment>();

        AddKochSide(topLeft, topRight, iterations, segments);
        AddKochSide(topRight, bottomRight, iterations, segments);
        AddKochSide(bottomRight, bottomLeft, iterations, segments);
        AddKochSide(bottomLeft, topLeft, iterations, segments);
        return segments;
    }

    /**
     * Subdivise récursivement un côté en quatre segments.
     */
    private static void AddKochSide(
        Vector2 start,
        Vector2 end,
        int depth,
        List<Segment> segments)
    {
        if (depth == 0)
        {
            segments.Add(new Segment(start, end));
            return;
        }

        Vector2 third = (end - start) / 3f;
        Vector2 first = start + third;
        Vector2 second = end - third;
        Vector2 peak = first + Rotate(second - first, -Mathf.PI / 3f);

        AddKochSide(start, first, depth - 1, segments);
        AddKochSide(first, peak, depth - 1, segments);
        AddKochSide(peak, second, depth - 1, segments);
        AddKochSide(second, end, depth - 1, segments);
    }

    /**
     * Recherche la distance minimale entre un pixel et les segments du flocon.
     */
    private static float FindNearestDistance(Vector2 point, List<Segment> segments)
    {
        float nearestDistance = float.MaxValue;

        foreach (Segment segment in segments)
        {
            Vector2 direction = segment.end - segment.start;
            float position = Mathf.Clamp01(
                Vector2.Dot(point - segment.start, direction) / direction.sqrMagnitude);
            float distance = Vector2.Distance(
                point,
                segment.start + direction * position);
            nearestDistance = Mathf.Min(nearestDistance, distance);
        }

        return nearestDistance;
    }

    /**
     * Effectue une rotation 2D autour de l'origine.
     */
    private static Vector2 Rotate(Vector2 point, float angle)
    {
        float cosine = Mathf.Cos(angle);
        float sine = Mathf.Sin(angle);
        return new Vector2(
            point.x * cosine - point.y * sine,
            point.x * sine + point.y * cosine);
    }

    /**
     * Représente un segment du flocon.
     */
    private readonly struct Segment
    {
        public readonly Vector2 start;
        public readonly Vector2 end;

        public Segment(Vector2 start, Vector2 end)
        {
            this.start = start;
            this.end = end;
        }
    }
}
