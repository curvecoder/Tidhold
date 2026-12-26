import * as pdfjs from 'pdfjs-dist/legacy/build/pdf.mjs'
// The legacy build also runs on phones whose browser is a few years old.
import workerUrl from 'pdfjs-dist/legacy/build/pdf.worker.min.mjs?url'

export type PdfDocument = pdfjs.PDFDocumentProxy
export type PdfPage = pdfjs.PDFPageProxy
export type PdfLoading = pdfjs.PDFDocumentLoadingTask

pdfjs.GlobalWorkerOptions.workerSrc = workerUrl

// Written by the build (vite.config.ts): the fonts, character maps and image decoders PDF.js fetches when a file needs them.
const resources = `/assets/pdfjs-${pdfjs.version}/`

// Large enough for most documents to need few requests, which count against the server's request limit.
const rangeChunkBytes = 1024 * 1024

/** Opens the PDF at <c>url</c>. Only the parts of the pages shown are fetched, which spares a phone's mobile data. */
export function openPdf(url: string): PdfLoading {
  return pdfjs.getDocument({
    url,
    rangeChunkSize: rangeChunkBytes,
    disableAutoFetch: true,
    disableStream: true,
    cMapUrl: `${resources}cmaps/`,
    standardFontDataUrl: `${resources}standard_fonts/`,
    wasmUrl: `${resources}wasm/`,
    // The security policy forbids WebAssembly. PDF.js then uses its decoders written in JavaScript.
    useWasm: false,
  })
}

/** Whether a drawing stopped because it was cancelled, when its page left the screen or the zoom changed. */
export function isCancelled(error: unknown): boolean {
  return error instanceof pdfjs.RenderingCancelledException
}
