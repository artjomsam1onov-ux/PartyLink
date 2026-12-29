package basic

import (
	"TcNo-Acc-Switcher/internal/platform"
	"os"
	"path/filepath"
	"strings"
	"testing"
)

func TestPartyEdit(t *testing.T) {
	useGameStatsRoot(t)
	const key = "Epic Games"
	a, b := strings.Repeat("a", 32), strings.Repeat("b", 32)
	writeIdsFileForTest(t, key, map[string]string{a: "9", b: "10"})
	dir := func(n string) string {
		p, err := accountCacheDir(key, n)
		if err != nil || !strings.Contains(p, t.Name()) {
			t.Fatal("not a test location", err)
		}
		return p
	}
	for _, n := range []string{"9", "10", "занято"} {
		if err := os.MkdirAll(dir(n), 0700); err != nil {
			t.Fatal(err)
		}
		if err := os.WriteFile(filepath.Join(dir(n), "example.txt"), []byte(n), 0600); err != nil {
			t.Fatal(err)
		}
	}
	s := NewBasicService(&platform.PlatformService{})
	for _, tc := range [][3]string{{"10", "duplicate", "9"}, {"../test", "name", "9"}, {"занято", "duplicate", "9"}, {"12", "", "9"}, {"6", "changed", "9"}, {"Лето", "", "12"}, {"лето", "", "Лето"}} {
		if got := s.PartyEdit(a, tc[2], tc[0], false); got != tc[1] {
			t.Fatal(tc, got)
		}
	}
	content, err := os.ReadFile(filepath.Join(dir("лето"), "example.txt"))
	if err != nil || string(content) != "9" {
		t.Fatal("lost file", err)
	}
	if got := s.PartyEdit(a, "9", "", true); got != "changed" {
		t.Fatal("stale edit", got)
	}
	if got := s.PartyEdit(a, "лето", "", true); got != "" {
		t.Fatal(got)
	}
	ids, err := readIDs(key)
	if err != nil || len(ids) != 1 || ids[b] != "10" {
		t.Fatal(ids, err)
	}
	if _, err := os.Stat(dir("лето")); !os.IsNotExist(err) {
		t.Fatal("cache remains")
	}
	if _, err := os.Stat(filepath.Join(dir("10"), "example.txt")); err != nil {
		t.Fatal("other profile lost")
	}
}
