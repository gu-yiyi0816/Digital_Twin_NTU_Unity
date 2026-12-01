using UnityEngine;

/// <summary>Saved UI and traffic scenes use the same recovered OBJ with different root poses.</summary>
static class TrafficCampusMap
{
    // From NTU UI.unity: Environment parent pose, followed by the imported OBJ child pose.
    static readonly Matrix4x4 MapFromModel =
        Matrix4x4.TRS(new Vector3(0, 0, -1), new Quaternion(.01450943f, 0, 0, .9998948f), Vector3.one) *
        Matrix4x4.Translate(new Vector3(93.6f, -.05f, 0));
    static readonly Matrix4x4 ModelFromMap = MapFromModel.inverse;

    public static Matrix4x4 FromWorld(Transform model) => MapFromModel * model.worldToLocalMatrix;
    public static Vector3 ToWorld(Transform model, Vector3 mapPoint) =>
        model.TransformPoint(ModelFromMap.MultiplyPoint3x4(mapPoint));
}
