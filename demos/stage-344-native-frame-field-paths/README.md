# Stage 344 · Native addresses of nested local fields

The compiler verifies the declaring type and native offset of every field in a local address path. An immediately converted address then uses a single linear-memory slot owned by the frame. Matching immediate indirect reads, whole-value copies, and clearing the local observe the same bytes. A managed byref call on the same promoted local (`SetStamp(ref record)`) also observes those bytes.

The fixture checks a native character write followed by a managed read, the independence of a snapshot after the original clears, the offsets of nested fields in two separate locals, and distinct addresses without dereferencing them. It also shares such a local with a managed byref call.

```sh
npm run demo -- stage-344-native-frame-field-paths --no-rebuild
```

Use the generated compiler or set `STANDARDWASM_COMPILER_PATH`. Windows x86 CLR, Node and Edge should return 65334, 6500, 1, 1 and 202. The runner records results in `artifacts/stage-344-native-frame-field-paths/results.json`.
