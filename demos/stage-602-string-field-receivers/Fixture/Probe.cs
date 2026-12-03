namespace StringFieldReceivers
{
    // Stage 602 (#329, swarm G1; real support is #502): char.ToString(char) calls CoreLib's
    // String.CreateFromChar, which writes the new string's first character with
    //   call String::FastAllocateString(1); dup; ldarg.0; stfld String::_firstChar
    // That is valid IL on a string receiver, but System.String is not a class layout and no string
    // lowering claims this store, so the build is a located unsupported -2 at the stfld, not a
    // malformed -1 (which would also abort a decision 0180 trapping build).
    public static class Probe
    {
        public static int CharToString() => char.ToString('x') == "x" ? 1 : 0;

        // Strings that never write a CoreLib String field still compile.
        public static int Concatenated() => ("ab" + "cd").Length * 10 + ("ab" == "a" + "b" ? 1 : 0);
    }
}
