using System.Collections.Generic;
using GGFramework.GGLua;
using LuaFramework;

// Keep generated ToLua bindings and existing C# injection points source compatible.
public class LuaInject
{
    private static readonly Dictionary<string, string> files = new Dictionary<string, string>();
    private static LuaManager owner;
    private static LuaPatches patches;

    public static void AddHotfixLuaFile(string className, string luaFile)
    {
        patches?.AddHotfixLuaFile(className, luaFile);
        files[className] = luaFile;
    }

    private static LuaPatches Current()
    {
        var facade = AppFacade.Instance;
        if (facade == null || !GameManager.Initialed || facade.GetManager<GameManager>(ManagerName.Game) == null)
            return null;
        var lua = facade.GetManager<LuaManager>(ManagerName.Lua);
        if (lua == null) return null;
        if (owner != lua || patches == null)
        {
            var next = new LuaPatches(new ManagerRuntime(lua));
            foreach (var pair in files) next.AddHotfixLuaFile(pair.Key, pair.Value);
            owner = lua;
            patches = next;
        }
        return patches;
    }

    public static bool HasPatch(string className, string luaFunc) =>
        files.ContainsKey(className) && Current()?.HasPatch(className, luaFunc) == true;

    public static object CallPatch(string luaFile, string luaFunc, params object[] args) =>
        Current()?.CallPatch(luaFile, luaFunc, args);

    private sealed class ManagerRuntime : ILuaRuntime
    {
        private readonly LuaManager lua;
        internal ManagerRuntime(LuaManager lua) => this.lua = lua;
        public void Load(string file) => lua.DoFile(file);
        public bool HasFunction(string name)
        {
            using var function = lua.GetFunction(name, false);
            return function != null;
        }
        public object[] Call(string name, object[] args) => lua.CallFunction(name, args);
    }
}
