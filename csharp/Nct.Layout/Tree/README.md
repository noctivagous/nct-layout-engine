# Optional tree management

`TreeDocument<T>` owns an ordered forest with unique, document-scoped string IDs and caller-owned payloads. It has no dependency on layout, components, browser DOM, or host measurement. The geometry kernel does not depend on it. Roots include nodes detached from a parent; detach preserves identity and descendants within the same document. Cross-document transfer is not supported.

`Move` validates ownership, the destination index, and cycle prevention before changing either parent. Its index is interpreted after removal from the old siblings. `RemoveSubtree` removes a branch from document lookup and returns its former nodes in preorder, retaining their internal descendant links for the caller; removed nodes cannot be reinserted through this API. Consumers own any destruction, disposal, or DOM-specific lifetime policy. IDs may be reused only after removal, so callers holding old nodes must use object identity, not ID alone, to distinguish generations.

Version and `Changed` track structural changes only. Mutating a payload does not change the version. Events are synchronous and run after the mutation has committed; callers should not throw from listeners. Batching, undo, cross-document adoption, attribute notifications, and integration with the builder, browser, or `LayoutHost` are future work.
