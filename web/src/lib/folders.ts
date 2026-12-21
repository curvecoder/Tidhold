/** A file to upload with its path below the folder that receives it. */
export interface PickedFile {
  file: File
  path: string
}

/** What a folder upload creates: its folders, parents first, then its files. */
export interface PickedTree {
  files: PickedFile[]
  folders: string[]
}

/** The part of a browser's FileSystemEntry that a drop needs. */
export interface DroppedEntry {
  readonly name: string
  readonly isFile: boolean
  readonly isDirectory: boolean
}

interface DroppedFile extends DroppedEntry {
  file(success: (file: File) => void, failure?: (error: DOMException) => void): void
}

interface DroppedFolder extends DroppedEntry {
  createReader(): { readEntries(success: (entries: DroppedEntry[]) => void, failure?: (error: DOMException) => void): void }
}

/** Files from a picker: a folder picker names each file by its path inside the chosen folder. */
export function treeFromInput(files: ArrayLike<File>): PickedTree {
  const picked = Array.from(files, (file) => ({ file, path: file.webkitRelativePath === '' ? file.name : file.webkitRelativePath }))
  return { files: picked, folders: foldersOf(picked.map((file) => parentOf(file.path)), []) }
}

/** Files and folders dropped on the page, read down to the last level. Empty folders are kept. */
export async function treeFromEntries(entries: DroppedEntry[]): Promise<PickedTree> {
  const files: PickedFile[] = []
  const folders: string[] = []
  for (const entry of entries) {
    await collect(entry, '', files, folders)
  }

  return { files, folders: foldersOf(files.map((file) => parentOf(file.path)), folders) }
}

async function collect(entry: DroppedEntry, parent: string, files: PickedFile[], folders: string[]): Promise<void> {
  const path = parent === '' ? entry.name : `${parent}/${entry.name}`
  if (entry.isFile) {
    files.push({ file: await fileOf(entry as DroppedFile), path })
    return
  }

  if (!entry.isDirectory) {
    return
  }

  folders.push(path)
  for (const child of await childrenOf(entry as DroppedFolder)) {
    await collect(child, path, files, folders)
  }
}

function fileOf(entry: DroppedFile): Promise<File> {
  return new Promise((resolve, reject) => entry.file(resolve, reject))
}

// readEntries hands over at most about a hundred entries per call. An empty batch marks the end.
async function childrenOf(folder: DroppedFolder): Promise<DroppedEntry[]> {
  const reader = folder.createReader()
  const children: DroppedEntry[] = []
  for (;;) {
    const batch = await new Promise<DroppedEntry[]>((resolve, reject) => reader.readEntries(resolve, reject))
    if (batch.length === 0) {
      return children
    }

    children.push(...batch)
  }
}

function parentOf(path: string): string {
  const slash = path.lastIndexOf('/')
  return slash < 0 ? '' : path.slice(0, slash)
}

// Every folder and its ancestors once, parents before their children so that each can be created in turn.
function foldersOf(fileParents: string[], explicit: string[]): string[] {
  const all = new Set<string>()
  for (const folder of [...fileParents, ...explicit]) {
    const names = folder === '' ? [] : folder.split('/')
    names.forEach((_, index) => all.add(names.slice(0, index + 1).join('/')))
  }

  return [...all].sort((a, b) => a.split('/').length - b.split('/').length || a.localeCompare(b))
}
