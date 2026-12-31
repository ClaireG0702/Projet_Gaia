using UnityEngine;

public class PerceptronController : MonoBehaviour
{
    public const int InputCount = 5;   // 4 réelles + 1 biais
    public const int OutputCount = 2;
    public const int WeightCount = InputCount * OutputCount;

    private float[,] weights = new float[InputCount, OutputCount];

    public float[] GetWeights()
    {
        var w = new float[WeightCount];
        int k = 0;
        for (int i = 0; i < InputCount; i++)
            for (int o = 0; o < OutputCount; o++)
                w[k++] = weights[i, o];
        return w;
    }

    public void SetWeights(float[] w)
    {
        int k = 0;
        for (int i = 0; i < InputCount; i++)
            for (int o = 0; o < OutputCount; o++)
                weights[i, o] = w[k++];
    }

    public void Forward(float[] inputs, out float turn, out float thrust)
    {
        float o0 = weights[4, 0];  // biais
        float o1 = weights[4, 1];
        for (int i = 0; i < 4; i++)
        {
            o0 += inputs[i] * weights[i, 0];
            o1 += inputs[i] * weights[i, 1];
        }
        turn = (float)System.Math.Tanh(o0);
        thrust = ((float)System.Math.Tanh(o1) + 1f) * 0.5f;
    }
}