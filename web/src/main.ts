import { mount } from 'svelte'
import './app.css'
import App from './App.svelte'
import { registerShellWorker } from './lib/shell'

const target = document.getElementById('app')
if (target === null) {
  throw new Error('The #app element is missing from index.html.')
}

export default mount(App, { target })

// Registered once the page has loaded, so the worker's first downloads never slow down the first display.
window.addEventListener('load', () => void registerShellWorker(navigator, import.meta.env.DEV))
