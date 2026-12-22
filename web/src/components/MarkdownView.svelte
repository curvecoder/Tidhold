<script lang="ts">
  import { parseMarkdown, type Inline } from '../lib/markdown'

  let { source }: { source: string } = $props()

  const blocks = $derived(parseMarkdown(source))

  // The panel's own title is a level 3 heading: the document's headings come under it.
  function headingTag(level: number): string {
    return `h${Math.min(level + 3, 6)}`
  }
</script>

{#snippet line(parts: Inline[])}
  {#each parts as part, index (index)}
    {#if part.kind === 'strong'}<strong>{part.text}</strong>{:else if part.kind === 'em'}<em>{part.text}</em>{:else if part.kind === 'code'}<code>{part.text}</code>{:else if part.kind === 'link'}<a href={part.href} target="_blank" rel="noopener noreferrer">{part.text}</a>{:else}{part.text}{/if}
  {/each}
{/snippet}

<div class="markdown" data-testid="markdown-preview">
  {#each blocks as block, index (index)}
    {#if block.kind === 'heading'}
      <svelte:element this={headingTag(block.level)}>{@render line(block.content)}</svelte:element>
    {:else if block.kind === 'paragraph'}
      <p>{@render line(block.content)}</p>
    {:else if block.kind === 'quote'}
      <blockquote>{@render line(block.content)}</blockquote>
    {:else if block.kind === 'code'}
      <pre><code>{block.text}</code></pre>
    {:else if block.kind === 'list'}
      {#if block.ordered}
        <ol>{#each block.items as item, itemIndex (itemIndex)}<li>{@render line(item)}</li>{/each}</ol>
      {:else}
        <ul>{#each block.items as item, itemIndex (itemIndex)}<li>{@render line(item)}</li>{/each}</ul>
      {/if}
    {:else}
      <hr />
    {/if}
  {/each}
</div>

<style>
  .markdown {
    overflow-wrap: anywhere;
    line-height: 1.5;
  }

  .markdown pre {
    overflow-x: auto;
    padding: 8px 12px;
    border-radius: var(--radius-control);
    background: var(--sunken);
    font-family: var(--mono);
  }

  .markdown blockquote {
    margin: 0 0 12px;
    padding-left: 12px;
    border-left: 3px solid var(--border-strong);
    color: var(--secondary);
  }
</style>
