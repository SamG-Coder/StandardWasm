# Stage 800 · Overloads that differ only in a struct span's element

Run `npm run demo -- stage-800-struct-span-overloads` on Windows with the .NET 10 SDK, the x86 runtime, Node and
Microsoft Edge.

The combined WinForms run stopped before producing a module, at status -5 at `System.Windows.Forms` MethodDef 11767,
IL 0xD4: `ToolStrip.PaintInsertionMark` calls `Graphics.DrawLines(Pen, ReadOnlySpan<Point>)` (#232). System.Drawing.Common
also has `DrawLines(Pen, ReadOnlySpan<PointF>)`. Decision 0222 gives `ReadOnlySpan<T>` of every blittable struct `T` one
signature key, `StructByteSpan`, and member resolution compares parameter keys. So both overloads matched, and the
resolver reported an ambiguity (-5).

Lane C2's 30c7e43d makes `BundleSignatures.MatchReference` also compare the span's element type when both sides are
`StructByteSpan` (lane A reached the same fix independently). C2's test is in Stage 764. This stage adds the WinForms
shape: the overloads live in another assembly and bind through MemberRefs.

[Fixture](Fixture/Kernels.cs) calls [Lib](Lib/Canvas.cs)'s instance and static overloads on `ReadOnlySpan<Point>` and
`ReadOnlySpan<PointF>` through MemberRefs:
- before the fix, the build returned -5;
- now each call binds its own overload, matching the x86 CLR in Node and Edge.

The spans are default values passed straight through, because decision 0222's struct spans support only their fused
shapes.
