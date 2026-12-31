using UnityEngine;

// Agent avec comportements boids + consommation de biomasse (boucle gaïenne)
public class BoidAgent : MonoBehaviour
{
    [Header("Boids")]
    public float separationRadius = 1.5f;
    public float alignmentRadius = 3f;
    public float cohesionRadius = 3f;
    public float separationWeight = 1.5f;
    public float alignmentWeight = 1.0f;
    public float cohesionWeight = 1.0f;
    public float maxSpeed = 3f;

    [Header("Consommation")]
    public float consumeRate = 0.5f;

    [Header("Perceptron")]
    public PerceptronController perceptron;

    [Header("Références")]
    public DiamondSquare terrain;
    public SnowAutomaton snow;
    public VegetationAutomaton vegetation;
    public FlockManager manager;

    public float BiomassConsumed { get; private set; }
    public Vector3 Velocity => velocity;

    private Vector3 velocity;

    public void ResetAgent(Vector3 position)
    {
        transform.position = position;
        velocity = Random.insideUnitSphere.normalized * maxSpeed * 0.3f;
        velocity.y = 0f;
        BiomassConsumed = 0f;
        if (velocity.sqrMagnitude > 0.001f)
            transform.rotation = Quaternion.LookRotation(velocity, Vector3.up);
    }

    public void SetWeights(float[] weights)
    {
        if (perceptron != null) perceptron.SetWeights(weights);
    }

    private void Update()
    {
        if (terrain == null || manager == null) return;

        Vector3 force = ComputeBoidForce();
        if (perceptron != null) 
            force += ComputePerceptronForce();
        velocity += force * maxSpeed * Time.deltaTime;
        velocity = Vector3.ClampMagnitude(velocity, maxSpeed);
        velocity.y = 0f;

        MoveAgent();
        ConsumeBiomass();
    }

    private Vector3 ComputePerceptronForce()
    {
        float[] inputs = BuildInputs();
        perceptron.Forward(inputs, out float turn, out float thrust);

        if (Mathf.Abs(turn) > 0.001f)
            velocity = Quaternion.Euler(0, turn * 90f * Time.deltaTime, 0) * velocity;

        Vector3 dir = velocity.sqrMagnitude > 0.01f ? velocity.normalized : transform.forward;
        return dir * thrust * 2f;
    }

    private float[] BuildInputs()
    {
        float biomass = 0f;
        if (vegetation != null) vegetation.TryGetBiomass(transform.position, out biomass);

        float snowNorm = 0f;
        if (snow != null) snowNorm = Mathf.Clamp01(snow.GetSnowDepth(transform.position) / 0.5f);

        float neighborDist = 1000f;
        foreach (var other in manager.Agents)
        {
            if (other == this) continue;
            float d = Vector3.Distance(transform.position, other.transform.position);
            if (d < neighborDist) neighborDist = d;
        }
        float neighborInv = Mathf.Clamp01(1f / (1f + neighborDist));

        float altitude = terrain.GetHeight(transform.position) / Mathf.Max(0.01f, terrain.HeightScale);

        return new float[] { biomass, snowNorm, neighborInv, altitude };
    }

    private Vector3 ComputeBoidForce()
    {
        Vector3 sep = Vector3.zero, ali = Vector3.zero, coh = Vector3.zero;
        int aliCount = 0, cohCount = 0;

        foreach (var other in manager.Agents)
        {
            if (other == this) continue;
            Vector3 diff = other.transform.position - transform.position;
            float d = diff.magnitude;
            if (d < separationRadius && d > 0.001f) sep -= diff / d;
            if (d < alignmentRadius) { ali += other.Velocity; aliCount++; }
            if (d < cohesionRadius) { coh += other.transform.position; cohCount++; }
        }

        if (aliCount > 0) ali /= aliCount;
        if (cohCount > 0) coh = coh / cohCount - transform.position;

        return sep * separationWeight + ali * alignmentWeight + coh * cohesionWeight;
    }

    private void MoveAgent()
    {
        Vector3 pos = transform.position + velocity * Time.deltaTime;
        pos.y = terrain.GetHeight(pos);

        Vector3 local = terrain.transform.InverseTransformPoint(pos);
        float half = terrain.MapSize * 0.5f - 0.5f;
        if (local.x < -half) { local.x = -half; velocity.x = Mathf.Abs(velocity.x); }
        if (local.x > half)  { local.x = half;  velocity.x = -Mathf.Abs(velocity.x); }
        if (local.z < -half) { local.z = -half; velocity.z = Mathf.Abs(velocity.z); }
        if (local.z > half)  { local.z = half;  velocity.z = -Mathf.Abs(velocity.z); }
        pos = terrain.transform.TransformPoint(local);
        pos.y = terrain.GetHeight(pos);

        transform.position = pos;
        if (velocity.sqrMagnitude > 0.01f)
            transform.rotation = Quaternion.LookRotation(velocity, Vector3.up);
    }

    private void ConsumeBiomass()
    {
        if (vegetation == null) return;
        if (!vegetation.TryGetBiomass(transform.position, out float b)) return;
        if (b <= 0.01f) return;

        float amount = Mathf.Min(b, consumeRate * Time.deltaTime);
        vegetation.ConsumeBiomass(transform.position, amount);
        BiomassConsumed += amount;
    }
}