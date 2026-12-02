using System.Runtime.InteropServices;
using Windows.Win32.Foundation;
using Windows.Win32.UI.Input.KeyboardAndMouse;

// Stage 374 (#329 lane C): the thread keyboard state and layout translation WinForms reads.
// SetKeyboardState and GetKeyState are thread-local, and MapVirtualKeyW is a layout lookup, so the
// Windows oracle needs no visible window and no real input.
public static unsafe class KeyboardInput
{
    // Replaces the thread keyboard state: up to two keys down, one key toggled.
    public static int SetKeys(int down, int alsoDown, int toggled)
    {
        byte* state = stackalloc byte[256];
        for (int i = 0; i < 256; i++) state[i] = 0;
        if (down != 0) state[down] = 0x80;
        if (alsoDown != 0) state[alsoDown] = 0x80;
        if (toggled != 0) state[toggled] |= 1;
        return SetKeyboardState(state).Value;
    }

    public static int KeyState(int key) => GetKeyState(key);

    public static int SnapshotKey(int key)
    {
        byte* state = stackalloc byte[256];
        return GetKeyboardState(state).Value == 0 ? -1 : state[key];
    }

    public static uint MapKey(uint code, uint type) => MapVirtualKeyW(code, (MAP_VIRTUAL_KEY_TYPE)type);

    [DllImport("USER32.dll", ExactSpelling = true, SetLastError = true)]
    private static extern BOOL SetKeyboardState(byte* state);
    [DllImport("USER32.dll", ExactSpelling = true, SetLastError = true)]
    private static extern BOOL GetKeyboardState(byte* state);
    [DllImport("USER32.dll", ExactSpelling = true)]
    private static extern short GetKeyState(int key);
    [DllImport("USER32.dll", ExactSpelling = true)]
    private static extern uint MapVirtualKeyW(uint code, MAP_VIRTUAL_KEY_TYPE type);
}

namespace Windows.Win32.UI.Input.KeyboardAndMouse
{
    internal enum MAP_VIRTUAL_KEY_TYPE : uint
    {
    }
}
