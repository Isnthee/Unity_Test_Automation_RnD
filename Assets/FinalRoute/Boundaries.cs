namespace EllenQA.Final
{
// Spatial conditions for the full route. The policy also uses these points for navigation.
using UnityEngine;
internal static class Boundaries {
    public static readonly Vector4[][] checks = {
        new Vector4[]{new Vector4(23f, -3.3f,1.9f,0.9f)}, // Zone1
        new Vector4[]{new Vector4(37.5f, -6.9f,1,3)}, // Zone2
        new Vector4[]{new Vector4(70f, 3.017f,1.5f,3)}, // Zone3a
        new Vector4[]{new Vector4(80.4f, 3.1f,1.5f, 1.5f),new Vector4(80.4f, 6.8f,2.3f, 0.7f),new Vector4(80.4f, 10.9f,2.3f, 0.7f),new Vector4(88f, 11.1f,1.5f, 1.2f),new Vector4(96.5f, 24.9f,1.6f, 1.2f),new Vector4(91.5f, 25.6f,1.6f, 1.6f),new Vector4(86.8f, 20.1f,1.2f,1.2f)}, // Zone3b
        new Vector4[]{new Vector4(81.2f, 20.1f,1f, 1.5f),new Vector4(73.5f, 14.1f,1.5f, 1.5f),new Vector4(70.2f, 14.1f,1f, 1.5f),new Vector4(65.5f, 14.1f,1.2f,1.5f)}, // Zone3c
        new Vector4[]{new Vector4(58f, 14.1f,1.2f, 1.5f),new Vector4(45.5f, 14.1f,1.2f, 1.5f),new Vector4(38f, 14.1f,1.2f, 1.5f),new Vector4(26.5f, 14.1f,1.2f, 1.5f),new Vector4(19f, 14.1f,1.2f, 1.5f),new Vector4(12f, 14.1f,1.2f, 1.5f),new Vector4(7f, 12.1f,1.5f, 1.2f),new Vector4(-0.55f, 11.5f,0.6f, 1f),new Vector4(-7.2f, 9.1f,0.5f,2.5f)}, // Zone3d
        new Vector4[]{new Vector4(28f, -7.1f,1.5f, 1.5f),new Vector4(24.5f, -4.9f,0.7f, 0.8f),new Vector4(4.5f, -7.1f,1.2f, 1.5f),new Vector4(-7.7f, -7.1f,0.6f,2.5f)}, // Zone2b
        new Vector4[]{new Vector4(-3.5f, 0.85f,1f, 1.5f),new Vector4(-10f, 0.85f,1.2f, 1.5f),new Vector4(-17.3f, 0.85f,0.9f, 1.5f),new Vector4(-22f, 4.85f,1.7f, 1f),new Vector4(-24.9f, 3.7f,0.8f, 1f),new Vector4(-29.3f, 3.7f,0.7f, 1f),new Vector4(-30.87f, 1.4f,0.9f, 1f),new Vector4(-41f, 0.85f,1.8f,1.6f)}, // Zone4a
        new Vector4[]{new Vector4(-51.3f, 2.75f,1.1f, 0.8f),new Vector4(-61f, 8.7f,2f, 0.9f),new Vector4(-65f, 13f,2f, 0.9f),new Vector4(-73.5f, 0.85f,1f, 1.5f),new Vector4(-79f, -2.5f,1.6f,3.5f)}, // Zone4b
        new Vector4[]{new Vector4(-41.5f, -40.1f,1.5f, 1.5f),new Vector4(-40.2f, -35.1f,1.9f, 0.8f),new Vector4(-34.5f, -31.1f,2.3f, 0.9f),new Vector4(-27f, -31.1f,2.8f, 0.9f),new Vector4(-19f, -31.1f,2.5f, 1.2f),new Vector4(-4f, -31.1f,1.5f, 1.5f),new Vector4(-1f, -31.1f,1.4f,1.2f)}, // Zone4c
        new Vector4[]{new Vector4(-1f, -26.2f,1.9f, 0.8f),new Vector4(-1f, -22.1f,1.9f, 0.8f),new Vector4(-18f, -17f,1.6f, 0.8f),new Vector4(-1f, -12f,1.6f, 0.8f),new Vector4(-12.5f, -12f,1.6f, 0.9f),new Vector4(-15.5f, -8.1f,1.3f,1.2f)}, // Zone4d
        new Vector4[]{new Vector4(-25.5f, -8.1f,1.3f, 1.5f),new Vector4(-45f, -8.1f,2f, 2.4f),new Vector4(-68.5f, -8.1f,1.5f, 2.4f),new Vector4(-72f, -12.1f,1.9f, 0.8f),new Vector4(-72f, -17.1f,1.7f,1)}, // Zone4e
        new Vector4[]{new Vector4(-66.5f, -15.9f,0.9f, 0.7f),new Vector4(-34.5f, -16.6f,1.5f, 1.4f),new Vector4(-28f, -16f,1.7f, 1f),new Vector4(-25f, -15f,0.9f, 1f),new Vector4(-23f, -31.2f,1.2f,1.2f)}, // Zone4f
        new Vector4[]{new Vector4(-36f, -31.1f,1.5f, 1.2f),new Vector4(-39.5f, -40.1f,1.3f, 1.5f),new Vector4(-30.87f, -39.3f,0.95f, 1.6f),new Vector4(-22.87f, -39.3f,0.95f, 1.6f),new Vector4(-13.5f, -40.1f,1.6f, 1.5f),new Vector4(-4.5f, -38.9f,0.45f, 1f),new Vector4(-1.5f, -40.1f,1.4f,1.5f)}, // Zone4g
        new Vector4[]{new Vector4(-1.5f, -40.2f,0.8f, 1.2f),new Vector4(5f, -40.2f,1.6f, 1f),new Vector4(5f, -20f,2f, 3f),new Vector4(5f, 0.95f,1.9f, 1f),new Vector4(7.4f, 0.9f,0.9f,2.5f)}, // Zone4h
        new Vector4[]{new Vector4(12.6f, -7.1f,1,2)}, // Zone2c
    };
}
}
