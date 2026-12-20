using System.Collections;
using System.Collections.Concurrent;
using System.Globalization;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;

namespace TlaCs;

public enum CKind
{
    Null,
    Bool,
    Int,
    Str,
    Seq,
    Set,
    Map,
    Other,
}

/// <summary>
/// Canonical, structurally comparable value. Sets are sorted, maps are sorted by key and records
/// become maps from field name to value, so two equal states always render to the same text.
/// Rendering follows TLA+/TLC syntax (strings quoted, enums as strings, records as [f |-> v]).
/// </summary>
public sealed class CVal : IComparable<CVal>
{
    private static readonly CVal[] NoItems = [];
    private static readonly KeyValuePair<CVal, CVal>[] NoEntries = [];
    private string? text;

    private CVal(CKind kind)
    {
        Kind = kind;
    }

    public CKind Kind { get; }

    public bool Bool { get; private init; }

    public long Int { get; private init; }

    public string Str { get; private init; } = "";

    public CVal[] Items { get; private init; } = NoItems;

    public KeyValuePair<CVal, CVal>[] Entries { get; private init; } = NoEntries;

    public string Text => text ??= Render();

    public static readonly CVal Null = new(CKind.Null);
    public static readonly CVal True = new(CKind.Bool) { Bool = true };
    public static readonly CVal False = new(CKind.Bool) { Bool = false };

    public static CVal OfInt(long v) => new(CKind.Int) { Int = v };

    public static CVal OfStr(string v) => new(CKind.Str) { Str = v };

    public static CVal OfOther(string v) => new(CKind.Other) { Str = v };

    public static CVal OfSeq(CVal[] items) => new(CKind.Seq) { Items = items };

    public static CVal OfSet(IEnumerable<CVal> items)
    {
        var arr = items.ToArray();
        Array.Sort(arr);
        // Distinct after normalization (e.g. two objects with identical canonical form).
        var distinct = new List<CVal>(arr.Length);
        foreach (var v in arr)
        {
            if (distinct.Count == 0 || distinct[^1].CompareTo(v) != 0)
            {
                distinct.Add(v);
            }
        }

        return new CVal(CKind.Set) { Items = [.. distinct] };
    }

    public static CVal OfMap(IEnumerable<KeyValuePair<CVal, CVal>> entries)
    {
        var arr = entries.ToArray();
        Array.Sort(arr, (a, b) => a.Key.CompareTo(b.Key));
        return new CVal(CKind.Map) { Entries = arr };
    }

    public int CompareTo(CVal? other)
    {
        if (other is null)
        {
            return 1;
        }

        if (ReferenceEquals(this, other))
        {
            return 0;
        }

        if (Kind != other.Kind)
        {
            return Kind.CompareTo(other.Kind);
        }

        return Kind switch
        {
            CKind.Null => 0,
            CKind.Bool => Bool.CompareTo(other.Bool),
            CKind.Int => Int.CompareTo(other.Int),
            CKind.Str or CKind.Other => string.CompareOrdinal(Str, other.Str),
            _ => string.CompareOrdinal(Text, other.Text),
        };
    }

    public override string ToString() => Text;

    /// <summary>Looks up a map entry by key text.</summary>
    public CVal? Get(CVal key)
    {
        foreach (var e in Entries)
        {
            if (e.Key.CompareTo(key) == 0)
            {
                return e.Value;
            }
        }

        return null;
    }

    private string Render()
    {
        switch (Kind)
        {
            case CKind.Null:
                return "null";
            case CKind.Bool:
                return Bool ? "TRUE" : "FALSE";
            case CKind.Int:
                return Int.ToString(CultureInfo.InvariantCulture);
            case CKind.Str:
                return Quote(Str);
            case CKind.Other:
                return Str;
            case CKind.Seq:
                return "<<" + string.Join(", ", Items.Select(i => i.Text)) + ">>";
            case CKind.Set:
                return "{" + string.Join(", ", Items.Select(i => i.Text)) + "}";
            case CKind.Map:
                if (Entries.Length == 0)
                {
                    return "<<>>";
                }

                if (IsRecordLike)
                {
                    return "[" + string.Join(", ", Entries.Select(e => e.Key.Str + " |-> " + e.Value.Text)) + "]";
                }

                return "(" + string.Join(" @@ ", Entries.Select(e => e.Key.Text + " :> " + e.Value.Text)) + ")";
            default:
                return "?";
        }
    }

    public bool IsRecordLike => Kind == CKind.Map && Entries.Length > 0 && Entries.All(e => e.Key.Kind == CKind.Str && IsIdentifier(e.Key.Str));

    public static bool IsIdentifier(string s)
    {
        if (s.Length == 0 || !s.Any(char.IsLetter))
        {
            return false;
        }

        return s.All(c => c is (>= 'a' and <= 'z') or (>= 'A' and <= 'Z') or (>= '0' and <= '9') or '_');
    }

    public static string Quote(string s)
    {
        var sb = new StringBuilder(s.Length + 2);
        sb.Append('"');
        foreach (var c in s)
        {
            switch (c)
            {
                case '"': sb.Append("\\\""); break;
                case '\\': sb.Append("\\\\"); break;
                case '\n': sb.Append("\\n"); break;
                case '\t': sb.Append("\\t"); break;
                case '\r': sb.Append("\\r"); break;
                default: sb.Append(c); break;
            }
        }

        sb.Append('"');
        return sb.ToString();
    }

    /// <summary>
    /// Field-level difference between two values, as compact "path=value" items. Maps (and
    /// records) are diffed key by key so a one-entry change prints one entry.
    /// </summary>
    public static void Diff(string path, CVal before, CVal after, List<string> output)
    {
        if (before.CompareTo(after) == 0)
        {
            return;
        }

        if (before.Kind == CKind.Map && after.Kind == CKind.Map && before.Entries.Length > 0 && after.Entries.Length > 0)
        {
            int i = 0, j = 0;
            var b = before.Entries;
            var a = after.Entries;
            while (i < b.Length || j < a.Length)
            {
                int c = i >= b.Length ? 1 : j >= a.Length ? -1 : b[i].Key.CompareTo(a[j].Key);
                if (c == 0)
                {
                    Diff(Sub(path, b[i].Key), b[i].Value, a[j].Value, output);
                    i++;
                    j++;
                }
                else if (c < 0)
                {
                    output.Add(Sub(path, b[i].Key) + " removed");
                    i++;
                }
                else
                {
                    output.Add(Sub(path, a[j].Key) + "=" + a[j].Value.Text);
                    j++;
                }
            }

            return;
        }

        output.Add(path + "=" + after.Text);
    }

    private static string Sub(string path, CVal key) =>
        key.Kind == CKind.Str && IsIdentifier(key.Str) ? path + "." + key.Str : path + "[" + key.Text + "]";
}

/// <summary>Encodes arbitrary C# values into <see cref="CVal"/>.</summary>
public static class StateCodec
{
    private static readonly ConcurrentDictionary<Type, FieldInfo[]> FieldCache = new();

    public static CVal Encode(object? value)
    {
        switch (value)
        {
            case null:
                return CVal.Null;
            case bool b:
                return b ? CVal.True : CVal.False;
            case string s:
                return CVal.OfStr(s);
            case char ch:
                return CVal.OfStr(ch.ToString());
            case Enum e:
                return CVal.OfStr(e.ToString());
            case sbyte or byte or short or ushort or int or uint or long:
                return CVal.OfInt(Convert.ToInt64(value, CultureInfo.InvariantCulture));
            case ulong ul:
                return ul <= long.MaxValue ? CVal.OfInt((long)ul) : CVal.OfOther(ul.ToString(CultureInfo.InvariantCulture));
            case float or double or decimal:
                return CVal.OfOther(((IFormattable)value).ToString("R", CultureInfo.InvariantCulture));
            case DateTime or DateTimeOffset or TimeSpan or Guid:
                return CVal.OfStr(((IFormattable)value).ToString(null, CultureInfo.InvariantCulture));
            case ITuple tuple:
            {
                var items = new CVal[tuple.Length];
                for (int i = 0; i < tuple.Length; i++)
                {
                    items[i] = Encode(tuple[i]);
                }

                return CVal.OfSeq(items);
            }

            case IDictionary dict:
            {
                var entries = new List<KeyValuePair<CVal, CVal>>(dict.Count);
                foreach (DictionaryEntry e in dict)
                {
                    entries.Add(new(Encode(e.Key), Encode(e.Value)));
                }

                return CVal.OfMap(entries);
            }

            case IEnumerable seq:
            {
                var type = value.GetType();
                var items = new List<CVal>();
                if (TryGetKeyValueType(type, out var kvType))
                {
                    var keyProp = kvType.GetProperty("Key")!;
                    var valProp = kvType.GetProperty("Value")!;
                    var entries = new List<KeyValuePair<CVal, CVal>>();
                    foreach (var kv in seq)
                    {
                        entries.Add(new(Encode(keyProp.GetValue(kv)), Encode(valProp.GetValue(kv))));
                    }

                    return CVal.OfMap(entries);
                }

                foreach (var item in seq)
                {
                    items.Add(Encode(item));
                }

                return IsSetType(type) ? CVal.OfSet(items) : CVal.OfSeq([.. items]);
            }

            default:
            {
                var fields = FieldsOf(value.GetType());
                var entries = new KeyValuePair<CVal, CVal>[fields.Length];
                for (int i = 0; i < fields.Length; i++)
                {
                    entries[i] = new(CVal.OfStr(CleanName(fields[i].Name)), Encode(fields[i].GetValue(value)));
                }

                return CVal.OfMap(entries);
            }
        }
    }

    public static bool IsSetType(Type type) =>
        type.GetInterfaces().Any(i => i.IsGenericType &&
            (i.GetGenericTypeDefinition() == typeof(ISet<>) || i.GetGenericTypeDefinition() == typeof(IReadOnlySet<>)));

    private static bool TryGetKeyValueType(Type type, out Type kvType)
    {
        foreach (var i in type.GetInterfaces())
        {
            if (i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IEnumerable<>))
            {
                var arg = i.GetGenericArguments()[0];
                if (arg.IsGenericType && arg.GetGenericTypeDefinition() == typeof(KeyValuePair<,>))
                {
                    kvType = arg;
                    return true;
                }
            }
        }

        kvType = typeof(object);
        return false;
    }

    /// <summary>All instance fields of the type hierarchy, ordered by clean name.</summary>
    public static FieldInfo[] FieldsOf(Type type) => FieldCache.GetOrAdd(type, static t =>
    {
        var list = new List<FieldInfo>();
        for (var cur = t; cur is not null && cur != typeof(object) && cur != typeof(ValueType); cur = cur.BaseType)
        {
            list.AddRange(cur.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly));
        }

        return [.. list.OrderBy(f => CleanName(f.Name), StringComparer.Ordinal)];
    });

    public static string CleanName(string fieldName)
    {
        if (fieldName.StartsWith('<'))
        {
            int end = fieldName.IndexOf('>', StringComparison.Ordinal);
            if (end > 1)
            {
                return fieldName[1..end];
            }
        }

        return fieldName;
    }
}

/// <summary>Deep copy of model state (collections, arrays, records, structs). State must be tree-shaped.</summary>
public static class DeepCloner
{
    private static readonly ConcurrentDictionary<Type, Func<object, object>> Cloners = new();
    private static readonly ConcurrentDictionary<Type, bool> ImmutableCache = new();
    private static readonly Func<object, object> MemberwiseCloneFn =
        (Func<object, object>)Delegate.CreateDelegate(
            typeof(Func<object, object>),
            typeof(object).GetMethod("MemberwiseClone", BindingFlags.Instance | BindingFlags.NonPublic)!);

    public static object ShallowCopy(object value) => MemberwiseCloneFn(value);

    public static object? Clone(object? value)
    {
        if (value is null)
        {
            return null;
        }

        var type = value.GetType();
        return IsImmutable(type) ? value : Cloners.GetOrAdd(type, BuildCloner)(value);
    }

    public static bool IsImmutable(Type type) => ImmutableCache.GetOrAdd(type, static t =>
    {
        if (t.IsPrimitive || t.IsEnum || t == typeof(string) || t == typeof(decimal) || t == typeof(DateTime) ||
            t == typeof(DateTimeOffset) || t == typeof(TimeSpan) || t == typeof(Guid))
        {
            return true;
        }

        if (t.Namespace == "System.Collections.Immutable")
        {
            return true;
        }

        if (t.IsValueType && !t.IsGenericTypeDefinition)
        {
            // A struct whose fields are all immutable is immutable (a boxed copy is never shared mutably).
            return StateCodec.FieldsOf(t).All(f => f.FieldType != t && IsImmutable(f.FieldType));
        }

        return false;
    });

    private static Func<object, object> BuildCloner(Type type)
    {
        if (type.IsArray)
        {
            if (type.GetArrayRank() != 1)
            {
                throw new NotSupportedException($"Multi-dimensional arrays are not supported in model state ({type}).");
            }

            var elemImmutable = IsImmutable(type.GetElementType()!);
            return o =>
            {
                var copy = (Array)((Array)o).Clone();
                if (!elemImmutable)
                {
                    for (int i = 0; i < copy.Length; i++)
                    {
                        copy.SetValue(Clone(copy.GetValue(i)), i);
                    }
                }

                return copy;
            };
        }

        if (type.IsGenericType)
        {
            var def = type.GetGenericTypeDefinition();
            var args = type.GetGenericArguments();
            string? helper = null;
            if (def == typeof(List<>))
            {
                helper = nameof(CloneList);
            }
            else if (def == typeof(HashSet<>))
            {
                helper = nameof(CloneHashSet);
            }
            else if (def == typeof(SortedSet<>))
            {
                helper = nameof(CloneSortedSet);
            }
            else if (def == typeof(Dictionary<,>))
            {
                helper = nameof(CloneDictionary);
            }
            else if (def == typeof(SortedDictionary<,>))
            {
                helper = nameof(CloneSortedDictionary);
            }
            else if (def == typeof(Queue<>))
            {
                helper = nameof(CloneQueue);
            }
            else if (def == typeof(Stack<>))
            {
                helper = nameof(CloneStack);
            }
            else if (def == typeof(LinkedList<>))
            {
                helper = nameof(CloneLinkedList);
            }

            if (helper is not null)
            {
                var mi = typeof(DeepCloner).GetMethod(helper, BindingFlags.Static | BindingFlags.NonPublic)!.MakeGenericMethod(args);
                return mi.CreateDelegate<Func<object, object>>();
            }
        }

        // Class or struct: shallow copy (boxed structs copy too), then deep-copy mutable fields.
        var fields = StateCodec.FieldsOf(type).Where(f => !IsImmutable(f.FieldType) || f.FieldType == typeof(object)).ToArray();
        return o =>
        {
            var copy = MemberwiseCloneFn(o);
            foreach (var f in fields)
            {
                f.SetValue(copy, Clone(f.GetValue(o)));
            }

            return copy;
        };
    }

    private static T C<T>(T v) => (T)Clone(v)!;

    private static object CloneList<T>(object o)
    {
        var src = (List<T>)o;
        var r = new List<T>(src.Count);
        foreach (var x in src)
        {
            r.Add(C(x));
        }

        return r;
    }

    private static object CloneHashSet<T>(object o)
    {
        var src = (HashSet<T>)o;
        var r = new HashSet<T>(src.Comparer);
        foreach (var x in src)
        {
            r.Add(C(x));
        }

        return r;
    }

    private static object CloneSortedSet<T>(object o)
    {
        var src = (SortedSet<T>)o;
        var r = new SortedSet<T>(src.Comparer);
        foreach (var x in src)
        {
            r.Add(C(x));
        }

        return r;
    }

    private static object CloneDictionary<TK, TV>(object o)
        where TK : notnull
    {
        var src = (Dictionary<TK, TV>)o;
        var r = new Dictionary<TK, TV>(src.Count, src.Comparer);
        foreach (var kv in src)
        {
            r.Add(C(kv.Key), C(kv.Value));
        }

        return r;
    }

    private static object CloneSortedDictionary<TK, TV>(object o)
        where TK : notnull
    {
        var src = (SortedDictionary<TK, TV>)o;
        var r = new SortedDictionary<TK, TV>(src.Comparer);
        foreach (var kv in src)
        {
            r.Add(C(kv.Key), C(kv.Value));
        }

        return r;
    }

    private static object CloneQueue<T>(object o) => new Queue<T>(((Queue<T>)o).Select(C));

    private static object CloneStack<T>(object o) => new Stack<T>(((Stack<T>)o).Reverse().Select(C));

    private static object CloneLinkedList<T>(object o) => new LinkedList<T>(((LinkedList<T>)o).Select(C));
}
