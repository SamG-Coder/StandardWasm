// GDI+ image decoding from streams (lane D2 of #329, decision 0146): a gdiplus-host.mjs extension
// (createGdiplusHost({ extensions: [createGdiplusCodecs] })).
//
// GdipCreateBitmapFromStream(ICM) and GdipLoadImageFromStream(ICM) decode a PNG or BMP file from a
// host memory stream (memory-streams.mjs, shlwapi!SHCreateMemStream) with image-codecs.mjs. The
// result is a GDI+ bitmap with the file's pixel format, flags, raw format, resolution and palette,
// as Windows 11 reports them (Stage 484). The ICM variants decode identically: the decoder applies
// no color profile, and files carrying color-management chunks are a named error.
//
// A stream the guest implements, such as .NET's managed IStream wrapper behind Image.FromStream,
// is a named error until the host can call back into guest code (lane C2's helper, #360).
// GIF, JPEG, TIFF, ICO and metafiles are named errors too.

import { decodeImage } from "./image-codecs.mjs";
import { memoryStream } from "./memory-streams.mjs";

export function createGdiplusCodecs(context) {
    const { entry, writeUint, approximate, status: { Ok, InvalidParameter } } = context;
    const load = name => entry(name, (state, stream, out) => {
        if ((stream >>> 0) === 0 || (out >>> 0) === 0) return InvalidParameter;
        const bytes = memoryStream(state.memory, stream);
        if (!bytes)
            throw Error("StandardWasm gdiplus!" + name + ": the IStream at 0x" + (stream >>> 0).toString(16) +
                " is not a host memory stream (SHCreateMemStream); reading a stream the guest implements, such as .NET's " +
                "managed stream wrapper, needs lane C2's callback helper (#360)");
        const decoded = decodeImage(bytes, name);
        if (decoded.approximation) approximate(decoded.approximation);
        writeUint(state, name, out, context.createDecodedBitmap(state, name, decoded));
        return Ok;
    });
    return {
        GdipCreateBitmapFromStream: load("GdipCreateBitmapFromStream"),
        GdipCreateBitmapFromStreamICM: load("GdipCreateBitmapFromStreamICM"),
        GdipLoadImageFromStream: load("GdipLoadImageFromStream"),
        GdipLoadImageFromStreamICM: load("GdipLoadImageFromStreamICM")
    };
}
