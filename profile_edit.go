// PartyLink 3.0 • GPL-3.0. Compiled inside internal/basic.
package basic

import (
	"TcNo-Acc-Switcher/internal/paths"
	"TcNo-Acc-Switcher/internal/security"
	"os"
	"strings"
)

// Use the same identifier and cache location as the switcher. Never replace
// an unrelated directory or commit the new index if the move failed.
func (b *BasicService) PartyEdit(id, expected, next string, remove bool) string {
	const key = "Epic Games"
	if security.RequireUnlocked() != nil {
		return "locked"
	}
	if !remove {
		b.mu.Lock()
		defer b.mu.Unlock()
	}
	idsFileMu.Lock()
	defer idsFileMu.Unlock()
	f, err := readIdsFile(key)
	if err != nil || expected == "" || f.IDs[id] != expected {
		return "changed"
	}
	oldKey := paths.WindowsFileName(expected, 200)
	if oldKey == "" {
		return "name"
	}
	if !remove && (next == "" || paths.WindowsFileName(next, 200) != next || len([]rune(next)) > 60) {
		return "name"
	}
	for uid, label := range f.IDs {
		if uid == id {
			continue
		}
		normalized := paths.WindowsFileName(label, 200)
		if strings.EqualFold(oldKey, normalized) || (!remove && strings.EqualFold(next, normalized)) {
			return "duplicate"
		}
	}
	if remove {
		if err := b.ForgetAccount(key, id); err != nil {
			return "edit"
		}
		return ""
	}
	if expected == next {
		return ""
	}
	moved := false
	var src, dst string
	if !security.SavedAccountDataEncrypted() {
		src, err = accountCacheDir(key, expected)
		if err != nil {
			return "edit"
		}
		dst, err = accountCacheDir(key, next)
		if err != nil {
			return "edit"
		}
		stat, e := os.Lstat(src)
		if e != nil || !stat.IsDir() || stat.Mode()&os.ModeSymlink != 0 {
			return "missing"
		}
		if target, e := os.Lstat(dst); e == nil {
			if !os.SameFile(stat, target) {
				return "duplicate"
			}
		} else if !os.IsNotExist(e) {
			return "edit"
		}
		if src != dst {
			if os.Rename(src, dst) != nil {
				return "edit"
			}
			moved = true
		}
	}
	f.IDs[id] = next
	if err := writeIdsFile(key, f); err != nil {
		if moved && os.Rename(dst, src) != nil {
			return "rollback"
		}
		return "edit"
	}
	return ""
}
