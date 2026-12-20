<script lang="ts">
  import type { Kind } from '../lib/kinds'
  import File from '@lucide/svelte/icons/file'
  import FileArchive from '@lucide/svelte/icons/file-archive'
  import FileCode from '@lucide/svelte/icons/file-code'
  import FileImage from '@lucide/svelte/icons/file-image'
  import FileMusic from '@lucide/svelte/icons/file-music'
  import FileSpreadsheet from '@lucide/svelte/icons/file-spreadsheet'
  import FileText from '@lucide/svelte/icons/file-text'
  import FileType from '@lucide/svelte/icons/file-type'
  import FileVideo from '@lucide/svelte/icons/file-video-camera'
  import Folder from '@lucide/svelte/icons/folder'
  import Presentation from '@lucide/svelte/icons/presentation'

  let { kind }: { kind: Kind } = $props()

  const icons = {
    folder: Folder,
    image: FileImage,
    video: FileVideo,
    audio: FileMusic,
    pdf: FileType,
    document: FileText,
    sheet: FileSpreadsheet,
    slides: Presentation,
    archive: FileArchive,
    code: FileCode,
    text: FileText,
    other: File,
  } satisfies Record<Kind, unknown>

  const Icon = $derived(icons[kind])
</script>

<!-- The colour comes from the kind through app.css: the page's policy allows no inline style. -->
<span class="tile kind" data-kind={kind} aria-hidden="true"><Icon size={20} strokeWidth={1.75} /></span>
