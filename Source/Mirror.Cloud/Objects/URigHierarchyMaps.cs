using CUE4Parse.UE4.Assets.Exports.ControlRig;
using CUE4Parse.UE4.Assets.Exports.ControlRig.Rigs;

using Newtonsoft.Json;

/* ~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~ */
/* Rig hierarchy                                                                                                                    */
/*                                                                                                                                  */
/* A hierarchy keeps more than its elements. Beside them it carries the maps naming what each element used to be called and what it  */
/* used to hang off, and the reader fills both. Only the elements were ever written out, so everything else it read was dropped on   */
/* the way to json.                                                                                                                 */
/*                                                                                                                                  */
/* A rig cooked as a runtime asset is the case that needs them: its element list is empty, because the hierarchy is built as the rig */
/* runs, and the parenting it is built from lives in the parent map alone. Read without it the rig arrives with no bones at all.     */
/* ~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~ */

namespace Mirror.Cloud.Objects;

public class URigHierarchyMaps : URigHierarchy
{
    /* Across assemblies the base is reachable as protected alone, so it is overridden as that */
    protected override void WriteJson(JsonWriter writer, JsonSerializer serializer)
    {
        base.WriteJson(writer, serializer);

        WriteMap(writer, nameof(PreviousHierarchyNameMap), PreviousHierarchyNameMap);
        WriteMap(writer, nameof(PreviousHierarchyParentMap), PreviousHierarchyParentMap);
    }

    /* Written as a list of pairs rather than an object: a key is a type and a name together, and
     * naming a json field after it would leave whatever reads it back to take the name apart */
    private static void WriteMap(JsonWriter writer, string name, Dictionary<FRigHierarchyKey, FRigHierarchyKey>? map)
    {
        if (map is not { Count: > 0 })
        {
            return;
        }

        writer.WritePropertyName(name);
        writer.WriteStartArray();

        foreach (var pair in map)
        {
            writer.WriteStartObject();

            WriteKey(writer, "Key", pair.Key);
            WriteKey(writer, "Value", pair.Value);

            writer.WriteEndObject();
        }

        writer.WriteEndArray();
    }

    private static void WriteKey(JsonWriter writer, string name, FRigHierarchyKey key)
    {
        if (key.Element is not { } element)
        {
            return;
        }

        writer.WritePropertyName(name);
        writer.WriteStartObject();

        writer.WritePropertyName("Type");
        writer.WriteValue(element.Type.ToString());

        writer.WritePropertyName("Name");
        writer.WriteValue(element.Name.Text);

        writer.WriteEndObject();
    }
}
