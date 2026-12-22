<script lang="ts">
  import { defaultTones, iconShapes, type IconName, type IconPart, type Tone } from '../lib/icons'

  let { name, size = 20, tone }: { name: IconName; size?: number; tone?: Tone } = $props()

  const shapes = $derived(iconShapes[name])
  const lineWidths: Partial<Record<IconPart, number>> = { line: 2, 'detail-line': 1.6 }
</script>

<!-- Decoration only: the text beside the icon, or the label of its button, says what it is. -->
<svg class="icon" data-tone={tone ?? defaultTones[name]} width={size} height={size} viewBox="0 0 24 24" aria-hidden="true" focusable="false">
  {#each shapes as shape, index (index)}
    <path class={shape.part} d={shape.d} stroke-width={'width' in shape ? shape.width : lineWidths[shape.part]} />
  {/each}
</svg>

<style>
  .icon {
    flex: none;
  }

  .fill {
    fill: currentColor;
  }

  .soft {
    fill: currentColor;
    opacity: 0.5;
  }

  .detail {
    fill: var(--icon-detail);
  }

  .detail-soft {
    fill: var(--icon-detail);
    opacity: 0.3;
  }

  .line,
  .detail-line {
    fill: none;
    stroke-linecap: round;
    stroke-linejoin: round;
  }

  .line {
    stroke: currentColor;
  }

  .detail-line {
    stroke: var(--icon-detail);
  }

  [data-tone='yellow'] {
    color: var(--tone-yellow);
  }

  [data-tone='pink'] {
    color: var(--tone-pink);
  }

  [data-tone='teal'] {
    color: var(--tone-teal);
  }

  [data-tone='violet'] {
    color: var(--tone-violet);
  }

  [data-tone='red'] {
    color: var(--tone-red);
  }

  [data-tone='blue'] {
    color: var(--tone-blue);
  }

  [data-tone='green'] {
    color: var(--tone-green);
  }

  [data-tone='orange'] {
    color: var(--tone-orange);
  }

  [data-tone='brown'] {
    color: var(--tone-brown);
  }

  [data-tone='indigo'] {
    color: var(--tone-indigo);
  }

  [data-tone='slate'] {
    color: var(--tone-slate);
  }

  [data-tone='neutral'] {
    color: var(--secondary);
  }

  [data-tone='accent'] {
    color: var(--accent);
  }
</style>
