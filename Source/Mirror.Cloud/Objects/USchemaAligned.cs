using CUE4Parse.UE4.Assets.Exports;
using CUE4Parse.FileProvider;
using CUE4Parse.UE4.Assets;
using CUE4Parse.UE4.Assets.Objects;
using CUE4Parse.UE4.Assets.Objects.Unversioned;
using CUE4Parse.UE4.Assets.Readers;
using CUE4Parse.UE4.Objects.UObject;

using Serilog;

/* ~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~ */
/* Schema aligned                                                                                                                   */
/*                                                                                                                                  */
/* A class the mappings describe with fewer properties than the package counted through.                                            */
/*                                                                                                                                  */
/* An unversioned property is a number into a class's list of properties, so the two have to be the same list. Where the mappings    */
/* are short, every number past the missing one lands on the property before the one it meant, and the last of them fall off the end */
/* of the class entirely. A renderer that was switched off reads as one that never said so, and nothing about it looks wrong.        */
/*                                                                                                                                  */
/* The package says how long the list really is. The highest number it uses has to be the last property of the class, so a number    */
/* past the end of what the mappings hold is the mappings being short, and by exactly that much.                                     */
/*                                                                                                                                  */
/* Where the missing ones sit is decided the same way, by what the package does rather than by guessing: the gap is put at the last  */
/* place that leaves every number the package actually used pointing at a property that exists. Anything earlier would move a        */
/* property the package has already read correctly.                                                                                  */
/* ~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~ */

namespace Mirror.Cloud.Objects;

public class USchemaAligned : UObject
{
    /* Looked at once per class. The mappings are shared, so the answer is too. */
    private static readonly HashSet<string> Examined = [];

    public override void Deserialize(FAssetArchive Ar, long validPos)
    {
        try
        {
            Align(Ar);
        }
        catch (Exception e)
        {
            Log.Warning("Could not check {0} against its mappings: {1}", ExportType, e.Message);
        }

        base.Deserialize(Ar, validPos);

        try
        {
            ReadFoldedConstants(Ar, validPos);
        }
        catch (Exception e)
        {
            Log.Warning("Could not read the folded constants of {0}: {1}", ExportType, e.Message);
        }
    }

    private void ReadFoldedConstants(FAssetArchive Ar, long validPos)
    {
        if (SerializedSparseClassData is not null) return;
        if (!Flags.HasFlag(EObjectFlags.RF_ClassDefaultObject)) return;
        if (Ar.Owner is null || Ar.Position >= validPos) return;

        if (Ar.Owner.GetExportOrNull<UScriptStruct>(ConstantsStructName) is not { } shape) return;

        var from = Ar.Position;

        for (var step = -256; step <= 1200; step++)
        {
            var at = from + step;

            if (at < 0 || at >= validPos) continue;

            try
            {
                Ar.Position = at;

                var read = new FStructFallback(Ar, shape);

                if (Ar.Position != validPos) continue;

                SerializedSparseClassDataStruct = shape;
                SerializedSparseClassData = read;

                return;
            }
            catch
            {
                /* Landing anywhere but the start reads nonsense, which is how a wrong start is told
                 * from the right one */
            }
        }

        Ar.Position = from;
    }

    /* The compiler always names it this, so it is what the package is asked for */
    private const string ConstantsStructName = "AnimBlueprintGeneratedConstantData";

    private static readonly HashSet<string> Named = [];

    public static IPackage? WithFoldedConstants(AbstractFileProvider provider, string path, IPackage? package)
    {
        if (package is null) return null;

        string? said = null;

        foreach (var held in package.ExportsLazy)
        {
            if (held.Value is not { } one) continue;
            if (!one.Flags.HasFlag(EObjectFlags.RF_ClassDefaultObject)) continue;
            if (one is USchemaAligned || one.SerializedSparseClassData is not null) continue;

            var type = one.ExportType;

            lock (Named)
            {
                if (!Named.Add(type)) continue;
            }

            ObjectTypeRegistry.RegisterClass(type, typeof(USchemaAligned));

            said = type;
        }

        if (said is null) return package;

        return provider.TryLoadPackage(path, out var again) ? again : package;
    }

    private void Align(FAssetArchive Ar)
    {
        var type = ExportType;

        lock (Examined)
        {
            if (!Examined.Add(type)) return;
        }

        /* Only where the package counts through the class at all.
         *
         * A package that names its properties as it writes them has no numbering to be short for,
         * and the bytes at the front of it are not a header. Read as one they answer with whatever
         * they happen to say, which is a class asked to grow by hundreds of properties it has not
         * got. */
        if (Ar.Owner is null || !Ar.Owner.HasFlags(EPackageFlags.PKG_UnversionedProperties)) return;

        if (Ar.Owner.Mappings is not { } mappings || !mappings.Types.TryGetValue(type, out var schema)) return;

        var used = SlotsUsed(Ar);

        if (used.Count == 0) return;

        var own = schema.PropertyCount;
        var whole = schema.CountProperties(true);
        var highest = used.Max();

        /* Everything the package used is inside the class, so the mappings are as long as they need to be */
        if (highest < whole) return;

        var missing = highest - whole + 1;

        var at = Gap(schema, used, own, missing);

        if (at < 0)
        {
            Log.Warning(
                "{0} counts through {1} properties in the package and the mappings hold {2}, and there is nowhere to put the "
                + "difference that leaves what the package wrote pointing at properties that exist. Left as it is.",
                type, highest + 1, whole);

            return;
        }

        var rebuilt = new Dictionary<int, CUE4Parse.MappingsProvider.PropertyInfo>();

        foreach (var (index, info) in schema.Properties)
        {
            rebuilt[index < at ? index : index + missing] = info;
        }

        schema.Properties = rebuilt;
        schema.PropertyCount = own + missing;

        Log.Warning(
            "{0} counts through {1} properties in the package and the mappings hold {2}. The {3} the mappings do not know about "
            + "sit at {4}, which is the only place that leaves the rest reading as the package wrote them.",
            type, highest + 1, whole, missing, at);
    }

    /* Which numbers the package actually wrote, read without disturbing where the reader is */
    private static List<int> SlotsUsed(FAssetArchive Ar)
    {
        var found = new List<int>();
        var start = Ar.Position;

        try
        {
            var header = new FUnversionedHeader(Ar);

            if (header.HasValues)
            {
                using var walking = new FIterator(header);

                do
                {
                    found.Add(walking.Current.Val);
                } while (walking.MoveNext());
            }
        }
        finally
        {
            Ar.Position = start;
        }

        return found;
    }

    /* The last place the missing properties can sit without moving one the package already read */
    private static int Gap(CUE4Parse.MappingsProvider.Struct schema, List<int> used, int own, int missing)
    {
        for (var at = own; at >= 0; at--)
        {
            var stands = true;

            foreach (var slot in used)
            {
                /* Past the class's own properties is the super's, which the shift is what puts right */
                if (slot >= own + missing) continue;

                if (slot >= at && slot < at + missing)
                {
                    stands = false;

                    break;
                }

                if (!schema.Properties.ContainsKey(slot < at ? slot : slot - missing))
                {
                    stands = false;

                    break;
                }
            }

            if (stands) return at;
        }

        return -1;
    }
}
