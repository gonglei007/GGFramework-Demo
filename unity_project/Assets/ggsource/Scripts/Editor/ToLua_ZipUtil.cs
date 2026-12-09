using LuaInterface;

// Lua strings can represent either binary GZip or Base64 text.
public static class ToLua_ZipUtil
{
    [UseDefined]
    public static void Unzip() { }

    public static readonly string UnzipDefined = @"
		try
		{
			ToLua.CheckArgsCount(L, 1);
			byte[] input = ToLua.CheckByteBuffer(L, 1);
			bool isBase64 = LuaDLL.lua_type(L, 1) == LuaTypes.LUA_TSTRING
				&& (input.Length < 2 || input[0] != 31 || input[1] != 139);
			string output = isBase64
				? ZipUtil.Unzip(ToLua.ToString(L, 1))
				: ZipUtil.Unzip(input);
			LuaDLL.lua_pushstring(L, output);
			return 1;
		}
		catch (Exception e)
		{
			return LuaDLL.toluaL_exception(L, e);
		}";
}
