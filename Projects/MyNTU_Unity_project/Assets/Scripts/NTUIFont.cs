using UnityEngine;

/// <summary>Shared runtime font for Chinese labels created by scripts.</summary>
public static class NTUIFont
{
    private static Font chinese;

    public static Font Chinese
    {
        get
        {
            if (chinese == null)
                chinese = Resources.Load<Font>("Fonts & Materials/SIMKAI");

            return chinese != null
                ? chinese
                : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        }
    }
}
