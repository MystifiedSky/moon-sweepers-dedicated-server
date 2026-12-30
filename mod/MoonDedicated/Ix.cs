using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes;

namespace MoonDedicated
{
    // Late-bound access to the interop proxies BepInEx generates for the running game
    // (BepInEx/interop). Nothing here is referenced at build time: types and members are
    // found by name, so a game update that renames them makes the caller fail and fall back.
    internal static class Ix
    {
        const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.FlattenHierarchy;
        static readonly Dictionary<string, Type> types = new Dictionary<string, Type>();
        static MethodInfo castMethod, convertDelegate, typeFrom;

        public static Type T(string name)
        {
            if (types.TryGetValue(name, out var t)) return t;
            foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                try { t = asm.GetType(name, false); } catch { t = null; }
                if (t != null) return types[name] = t;
            }
            throw new TypeLoadException("interop type not found: " + name);
        }

        public static object Wrap(string type, IntPtr pointer) => pointer == IntPtr.Zero ? null : Activator.CreateInstance(T(type), pointer);
        public static IntPtr Ptr(object o) => o is Il2CppObjectBase b ? b.Pointer : IntPtr.Zero;

        public static object Cast(object o, Type t)
        {
            if (o == null || t.IsInstanceOfType(o)) return o;
            castMethod ??= typeof(Il2CppObjectBase).GetMethod("Cast", BindingFlags.Public | BindingFlags.Instance);
            return castMethod.MakeGenericMethod(t).Invoke(o, null);
        }

        public static object Get(object o, string name)
        {
            var t = o as Type ?? o.GetType(); var target = o is Type ? null : o;
            var p = t.GetProperty(name, Any);
            if (p != null) return p.GetValue(target);
            var f = t.GetField(name, Any);
            if (f != null) return f.GetValue(target);
            throw new MissingMemberException(t.FullName, name);
        }

        public static void Set(object o, string name, object value)
        {
            var t = o.GetType();
            var p = t.GetProperty(name, Any);
            if (p != null && p.CanWrite) { p.SetValue(o, Convert(value, p.PropertyType)); return; }
            var f = t.GetField(name, Any);
            if (f != null) { f.SetValue(o, Convert(value, f.FieldType)); return; }
            throw new MissingMemberException(t.FullName, name);
        }

        public static object Call(object o, string name, params object[] args) => Invoke(o.GetType(), o, name, args);
        public static object Static(string type, string name, params object[] args) => Invoke(T(type), null, name, args);

        static object Invoke(Type t, object target, string name, object[] args)
        {
            var flags = Any & ~(target == null ? BindingFlags.Instance : BindingFlags.Static);
            Exception last = null;
            foreach (var m in t.GetMethods(flags).Where(m => m.Name == name && !m.IsGenericMethodDefinition && m.GetParameters().Length == args.Length))
            {
                var ps = m.GetParameters(); var converted = new object[args.Length]; bool ok = true;
                for (int i = 0; i < args.Length && ok; i++)
                {
                    try { converted[i] = Convert(args[i], ps[i].ParameterType); }
                    catch (Exception e) { ok = false; last = e; }
                }
                if (!ok) continue;
                try { return m.Invoke(target, converted); }
                catch (TargetInvocationException e) { throw e.InnerException ?? e; }
            }
            throw new MissingMethodException(t.FullName + "." + name + "/" + args.Length + (last != null ? " (" + last.Message + ")" : ""));
        }

        static object Convert(object v, Type pt)
        {
            if (pt.IsByRef) pt = pt.GetElementType();
            if (v == null)
            {
                if (pt.IsValueType && Nullable.GetUnderlyingType(pt) == null) throw new InvalidCastException("null for " + pt.Name);
                return null;
            }
            if (pt.IsInstanceOfType(v)) return v;
            if (pt.IsEnum) return Enum.ToObject(pt, System.Convert.ToInt64(v));
            if (pt.IsPrimitive && v is IConvertible) return System.Convert.ChangeType(v, pt);
            if (v is Il2CppObjectBase && typeof(Il2CppObjectBase).IsAssignableFrom(pt)) return Cast(v, pt);
            if (v is Delegate d && typeof(Il2CppObjectBase).IsAssignableFrom(pt)) return Delegate(d, pt);
            throw new InvalidCastException(v.GetType().Name + " -> " + pt.Name);
        }

        public static object Delegate(Delegate d, Type il2cppDelegateType)
        {
            convertDelegate ??= typeof(DelegateSupport).GetMethods(BindingFlags.Public | BindingFlags.Static)
                .Single(m => m.Name == "ConvertDelegate" && m.IsGenericMethodDefinition && m.GetParameters().Length == 1);
            return convertDelegate.MakeGenericMethod(il2cppDelegateType).Invoke(null, new object[] { d });
        }

        public static object Action(Action a) => Delegate(a, T("Il2CppSystem.Action"));
        public static object Color(float r, float g, float b, float a = 1) => Activator.CreateInstance(T("UnityEngine.Color"), r, g, b, a);
        public static object Vec3(float x, float y, float z) => Activator.CreateInstance(T("UnityEngine.Vector3"), x, y, z);
        public static object Vec2(float x, float y) => Activator.CreateInstance(T("UnityEngine.Vector2"), x, y);

        public static object AddComponent(object gameObject, string type)
        {
            typeFrom ??= typeof(Il2CppType).GetMethod("From", new[] { typeof(Type) });
            var il2cppType = typeFrom.Invoke(null, new object[] { T(type) });
            return Cast(Call(gameObject, "AddComponent", il2cppType), T(type));
        }

        public static object GameObject(object component) => Get(component, "gameObject");
        public static void Active(object component, bool on) { if (component != null) Call(GameObject(component), "SetActive", on); }
        public static void Destroy(object component) { if (component != null) Static("UnityEngine.Object", "Destroy", GameObject(component)); }
    }
}
