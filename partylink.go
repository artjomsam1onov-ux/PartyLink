// PartyLink, 2026. GPL-3.0. Adapter for TCNOco/TcNo-Acc-Switcher.
// Build with the original embed_platforms.go and embed_gamestats.go.
package main

import "C"
import (
	"TcNo-Acc-Switcher/internal/basic"
	"TcNo-Acc-Switcher/internal/platform"
	"TcNo-Acc-Switcher/internal/security"
	"TcNo-Acc-Switcher/internal/winutil"
	"encoding/json"
	"errors"
	"fmt"
	"io"
	"log"
	"log/slog"
	"os"
	"path/filepath"
	"strings"
	"sync"
	"unsafe"
)

const game = "Epic Games"

var ps = &platform.PlatformService{}
var service = basic.NewBasicService(ps)
var once sync.Once
var initErr error
var gate sync.Mutex
var deps = basic.FlowDeps{PS: ps}

func setup() {
	log.SetOutput(io.Discard)
	slog.SetDefault(slog.New(slog.NewTextHandler(io.Discard, nil)))
	dir, err := platform.ResolveExeDir()
	if err == nil {
		err = platform.InitDataPaths(dir)
	}
	initErr = err
	if err == nil {
		basic.RegisterCredentialSessionBackups(service)
	}
}

type Response struct {
	Platform string                     `json:"platform"`
	Error    string                     `json:"error"`
	Accounts []basic.AccountListItemDTO `json:"accounts"`
	Active   string                     `json:"active"`
	Launcher string                     `json:"launcher"`
}

func classify(err error) string {
	if err == nil {
		return ""
	}
	msg := strings.ToLower(err.Error())
	switch {
	case strings.Contains(msg, "access is denied") || strings.Contains(msg, "permission denied") || strings.Contains(msg, "needsadmin"):
		return "access"
	case strings.Contains(msg, "locked") || strings.Contains(msg, "password"):
		return "locked"
	case strings.Contains(msg, "no session") || strings.Contains(msg, "incomplete") || strings.Contains(msg, "missing or empty") || strings.Contains(msg, "sign in to") || strings.Contains(msg, "no saved") || strings.Contains(msg, "snapshot"):
		return "expired"
	case strings.Contains(msg, "another process") || strings.Contains(msg, "being used") || strings.Contains(msg, "sharing violation"):
		return "busy"
	case strings.Contains(msg, "executable not found"):
		return "launcher"
	case strings.Contains(msg, "already") || strings.Contains(msg, "name is") || strings.Contains(msg, "in use"):
		return "name"
	case errors.Is(err, os.ErrNotExist):
		return "missing"
	}
	return "failed"
}
func perform(cmd, arg string) (r Response) {
	once.Do(setup)
	r.Platform = game
	if initErr != nil {
		r.Error = "init"
		return
	}
	if security.RequireUnlocked() != nil {
		r.Error = "locked"
		return
	}
	if cmd == "active" {
		live, e := basic.CurrentLiveUniqueID(deps, game)
		if e == nil {
			r.Active = live
		}
		return
	}
	exe, err := ps.ResolvePlatformExeFullPath(game)
	if err == nil && strings.EqualFold(filepath.Base(exe), "EpicGamesLauncher.exe") {
		if st, e := os.Stat(exe); e == nil && !st.IsDir() {
			r.Launcher = exe
		}
	}
	if cmd == "list" {
		r.Accounts, err = service.GetAccountsList(game)
		r.Error = classify(err)
		if r.Accounts == nil {
			r.Accounts = []basic.AccountListItemDTO{}
		}
		return
	}
	edit := cmd == "rename" || cmd == "remove"
	if r.Launcher == "" && !edit {
		r.Error = "launcher"
		return
	}
	if cmd == "open" {
		r.Error = classify(service.LaunchPlatform(game))
		return
	}
	release, running, e := winutil.TryAcquireSingleton()
	if e != nil || running {
		r.Error = "running"
		return
	}
	defer release()
	if edit {
		var changes struct{ ID, Old, Name string }
		if json.Unmarshal([]byte(arg), &changes) != nil || len(changes.ID) != 32 {
			r.Error = "changed"
			return
		}
		r.Error = service.PartyEdit(changes.ID, changes.Old, changes.Name, cmd == "remove")
		return
	}
	rows, err := service.GetAccountsList(game)
	if err != nil {
		r.Error = classify(err)
		return
	}
	live, _ := basic.CurrentLiveUniqueID(deps, game)
	known := false
	target := false
	for _, a := range rows {
		if strings.EqualFold(live, a.UniqueID) {
			known = true
		}
		if a.UniqueID == arg {
			target = true
			if cmd == "switch" && a.SavedDataBroken {
				r.Error = "expired"
				return
			}
		}
	}
	if (cmd == "switch" || cmd == "new") && live != "" && !known {
		r.Error = "unsaved"
		return
	}
	switch cmd {
	case "switch":
		if !target {
			r.Error = "missing"
			return
		}
		if !strings.EqualFold(live, arg) {
			err = service.SwapToAccount(game, arg, nil)
		}
	case "save":
		if live == "" {
			r.Error = "login"
			return
		}
		if arg == "" || strings.ContainsAny(arg, "\\/:*?\"<>|") || arg == "." || arg == ".." {
			r.Error = "name"
			return
		}
		for _, a := range rows {
			if strings.EqualFold(a.DisplayName, arg) != strings.EqualFold(a.UniqueID, live) {
				r.Error = "name"
				return
			}
		}
		err = service.SaveCurrent(game, arg)
	case "new":
		err = service.AddNew(game)
	default:
		err = fmt.Errorf("unknown operation")
	}
	r.Error = classify(err)
	return
}

//export PartyCall
func PartyCall(action *C.char, value *C.char, out *C.char, capacity C.int) (n C.int) {
	gate.Lock()
	defer gate.Unlock()
	defer func() {
		if recover() != nil {
			n = -1
		}
	}()
	b, err := json.Marshal(perform(C.GoString(action), C.GoString(value)))
	if err != nil || len(b) > int(capacity) {
		return -1
	}
	copy(unsafe.Slice((*byte)(unsafe.Pointer(out)), len(b)), b)
	return C.int(len(b))
}
func main() {}
