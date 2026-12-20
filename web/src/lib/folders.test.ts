import { describe, expect, it } from 'vitest'
import { treeFromEntries, treeFromInput, type DroppedEntry } from './folders'

function fileNamed(name: string, relativePath = ''): File {
  const file = new File(['x'], name)
  Object.defineProperty(file, 'webkitRelativePath', { value: relativePath })
  return file
}

function droppedFile(name: string): DroppedEntry {
  return { name, isFile: true, isDirectory: false, file: (success: (file: File) => void) => success(fileNamed(name)) } as DroppedEntry
}

// Browsers hand a folder's entries over in batches and end with an empty one.
function droppedFolder(name: string, children: DroppedEntry[], batch = 100): DroppedEntry {
  return {
    name,
    isFile: false,
    isDirectory: true,
    createReader: () => {
      let next = 0
      return {
        readEntries: (success: (entries: DroppedEntry[]) => void) => {
          success(children.slice(next, next + batch))
          next += batch
        },
      }
    },
  } as DroppedEntry
}

describe('treeFromInput', () => {
  it('treeFromInput_WhenAFolderWasPicked_KeepsEachFilePathAndItsFolders', () => {
    const tree = treeFromInput([fileNamed('a.jpg', 'Photos/2026/a.jpg'), fileNamed('b.txt', 'Photos/b.txt')])

    expect(tree.files.map((file) => file.path)).toEqual(['Photos/2026/a.jpg', 'Photos/b.txt'])
    expect(tree.folders).toEqual(['Photos', 'Photos/2026'])
  })

  it('treeFromInput_WhenFilesWerePicked_PutsThemInTheCurrentFolder', () => {
    const tree = treeFromInput([fileNamed('a.jpg')])

    expect(tree.files.map((file) => file.path)).toEqual(['a.jpg'])
    expect(tree.folders).toEqual([])
  })
})

describe('treeFromEntries', () => {
  it('treeFromEntries_WhenAFolderIsDropped_ListsFilesAndFoldersParentsFirst', async () => {
    const tree = await treeFromEntries([
      droppedFolder('Photos', [droppedFolder('2026', [droppedFile('a.jpg')]), droppedFolder('Empty', []), droppedFile('b.txt')]),
      droppedFile('notes.txt'),
    ])

    expect(tree.files.map((file) => file.path).sort()).toEqual(['Photos/2026/a.jpg', 'Photos/b.txt', 'notes.txt'])
    expect(tree.folders).toEqual(['Photos', 'Photos/2026', 'Photos/Empty'])
  })

  it('treeFromEntries_WhenAFolderComesInSeveralBatches_ReadsEveryBatch', async () => {
    const children = Array.from({ length: 5 }, (_, index) => droppedFile(`f${index}.txt`))

    const tree = await treeFromEntries([droppedFolder('Many', children, 2)])

    expect(tree.files).toHaveLength(5)
  })
})
