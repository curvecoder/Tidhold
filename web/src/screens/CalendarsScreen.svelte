<script lang="ts">
  import type { ApiClient } from '../lib/api'
  import { t } from '../lib/i18n.svelte'
  import CalendarsSection from '../components/CalendarsSection.svelte'

  let { api, userName }: { api: ApiClient; userName: string } = $props()
</script>

<h2>{t('calendars.title')}</h2>
<CalendarsSection {api} {userName} />
