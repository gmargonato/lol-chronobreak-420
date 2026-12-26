using System.Reflection;
using Chronobreak.GameServer.Scripting.CSharp;
using System.Runtime.CompilerServices;

// Optional: names of test classes to run, so they can run side by side in separate processes.
foreach (var test in Assembly.GetExecutingAssembly().GetTypes()
    .Where(t => t.Name.EndsWith("Tests", StringComparison.Ordinal) && (args.Length == 0 || args.Contains(t.Name))).OrderBy(t => t.Name))
{
    Console.WriteLine(test.Name);
    test.GetMethod("Run", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)!.Invoke(null, null);
}
if (Check.Count == 0) throw new InvalidOperationException("No regression checks ran.");
Console.WriteLine($"PASS ({Check.Count} checks)");

internal static class Check
{
    public static int Count { get; private set; }
    public static void That(bool ok, string scenario)
    {
        if (!ok) throw new InvalidOperationException(scenario);
        Count++;
    }

    // Only the engine fixtures need uninitialized units. Decisions run in the actual server library.
    public static T Blank<T>() where T : class => (T)RuntimeHelpers.GetUninitializedObject(typeof(T));

    private const BindingFlags Flags = BindingFlags.Public | BindingFlags.NonPublic |
                                       BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
    private static MemberInfo Find(ref object obj, string name, int? argc = null)
    {
        for (Type? type = obj as Type ?? obj.GetType(); type != null; type = type.BaseType)
        {
            if (argc.HasValue)
            {
                var m = type.GetMethods(Flags).SingleOrDefault(m => m.Name == name && m.GetParameters().Length == argc);
                if (m != null) return m;
            }
            else
            {
                var field = type.GetField(name, Flags) ?? type.GetField($"<{name}>k__BackingField", Flags);
                if (field != null) return field;
                if (type.GetProperty(name, Flags) is { } p) return p;
            }
        }
        if (obj is GenericBot)
        {
            foreach (var field in typeof(GenericBot).GetFields(Flags))
            {
                if (field.FieldType.DeclaringType != typeof(GenericBot) || !field.FieldType.IsClass ||
                    field.FieldType.GetMember(name, Flags).Length == 0 || field.GetValue(obj) is not { } module) continue;
                obj = module;
                return Find(ref obj, name, argc);
            }
        }
        throw new MissingMemberException(obj.ToString(), name);
    }

    public static T Get<T>(object obj, string name) => (T)(Find(ref obj, name) is FieldInfo f
        ? f.GetValue(obj) : ((PropertyInfo)Find(ref obj, name)).GetValue(obj))!;

    public static void Set(object obj, string name, object? value)
    {
        if (Find(ref obj, name) is FieldInfo f) f.SetValue(obj, value);
        else ((PropertyInfo)Find(ref obj, name)).SetValue(obj, value);
    }

    public static T Call<T>(object obj, string name, params object?[] args) =>
        (T)((MethodInfo)Find(ref obj, name, args.Length)).Invoke(obj, args)!;
    public static void Invoke(object obj, string name, params object?[] args) =>
        ((MethodInfo)Find(ref obj, name, args.Length)).Invoke(obj, args);
}
