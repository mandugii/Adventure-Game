using UnityEngine;
using static UnityEngine.Mathf;

public sealed class BlastRoad : MonoBehaviour
{
    public const float TileLength = 12;
    public MeshRenderer[] tiles;
    public Transform wave, sparks, dust;
    MaterialPropertyBlock heat;

    public void Draw(float distance, float lead, float impact, float speed)
    {
        float z = -1.12f - lead * 1.42f + Min(impact * 4, 1.5f);
        heat ??= new MaterialPropertyBlock();
        heat.SetFloat("_Front", z + .68f);
        for (int i = 0; i < tiles.Length; i++)
        {
            tiles[i].transform.localPosition = Vector3.forward * ((i-1)*TileLength - Repeat(distance,TileLength));
            tiles[i].SetPropertyBlock(heat);
        }
        wave.localPosition = Vector3.forward * z;
        sparks.localPosition = Vector3.forward * (z + .63f + Repeat(Time.time * 2, 1));
        dust.gameObject.SetActive(speed > 1 && impact == 0);
        dust.localPosition = Vector3.back * Repeat(distance, .28f);
    }
}
