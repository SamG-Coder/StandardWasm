# Stage 807 · In-place getter arguments

`size = new Size(size.Width + 1, size.Height + 1)` on a local compiles to an in-place construction whose arguments read the same location: `ldloca size; ldloca size; call Size::get_Width; …; call Size::.ctor`. WinForms does this in `ButtonBaseAdapter.LayoutOptions.LayoutTextAndImage` (@0xc6) and, on a parameter, in `ControlPaint.PaintTableCellBorder` (@0x14f) (#232). The pending location's own address inside the arguments was -2, because argument code could otherwise observe or write it before the constructor takes it.

**Getter reads of the pending location.** `ValueOperands.LowerAddressUse` now accepts exactly `ldloca L` (or `ldarga`) of the pending location followed by a plain call to an instance method with no other arguments that returns a value: a getter, or a MemberRef such as `System.Drawing.Size::get_Width`. It becomes a snapshot call on `L`'s current value (decision 0049). The CLR evaluates the argument before the constructor writes `L`, so the getter sees the same value. A callee that writes `this` is diagnosed when its own body is compiled. Any other use of the pending address keeps the -2.

`Probe.All` rebuilds a library struct from its own getters and from a method, a `System.Drawing.Size` and a `Rectangle` local, and a `Rectangle` parameter. A decision 0180 trapping build runs it in Edge, where it matches the x86 CLR without reaching a trap.

```sh
npm run demo -- stage-807-in-place-getter-arguments
```
