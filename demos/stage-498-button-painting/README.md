# Stage 498 · Themed push-button and STATIC painting

Run `npm run demo -- stage-498-button-painting` on Windows with the .NET 10 SDK, the x86 runtime and
Microsoft Edge, after `npm test`.

Lane D2 of #329, [decision 0170](../../docs/decisions/0170-button-and-static-system-classes.md).
Stage 497's fixture runs this stage's operations: hidden comctl32 v6 push buttons and text statics,
printed with `WM_PRINTCLIENT` into 32-bpp memory DCs. The Windows x86 oracle is recorded in
`oracle.json`. All 75 operations, pixels included, must match in Edge.

- **Push buttons:** normal, default, pressed, disabled, focused and hot. Each print checks the parent
  messages: parent background, `WM_CTLCOLORBTN`, and `NM_CUSTOMDRAW` pre-erase and pre-paint. The
  text is ClearType, with the "&Apply" prefix hidden.
- **Hot tracking:** leaving the button sends the `BCN_HOTITEMCHANGE` leaving notification.
- **Text statics:** left, centre and right, `SS_NOPREFIX`, two lines, and disabled (embossed,
  aliased text).
