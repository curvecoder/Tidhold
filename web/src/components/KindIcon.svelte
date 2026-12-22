<script lang="ts">
  import type { Kind } from '../lib/kinds'
  import type { IconName } from '../lib/icons'
  import Icon from './Icon.svelte'

  let { kind, size = 24 }: { kind: Kind; size?: number } = $props()

  const icons: Record<Kind, IconName> = {
    folder: 'folder',
    image: 'image',
    video: 'video',
    audio: 'audio',
    pdf: 'pdf',
    document: 'document',
    sheet: 'sheet',
    slides: 'slides',
    archive: 'archive',
    code: 'code',
    text: 'text',
    other: 'file',
  }
</script>

<!-- The hue comes from the icon's tone in Icon.svelte: the page's policy allows no inline style. -->
<span class="tile kind" data-kind={kind} aria-hidden="true"><Icon name={icons[kind]} {size} /></span>
