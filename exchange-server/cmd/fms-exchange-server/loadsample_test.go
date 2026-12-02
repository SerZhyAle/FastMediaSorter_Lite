package main

import (
	"testing"
	"time"
)

func TestLoadSampleInterval(t *testing.T) {
	cases := []struct {
		env, build string
		want       time.Duration
	}{
		{"", "0", 0},
		{"", "60", 60 * time.Second},
		{"0", "60", 0},
		{"-1", "60", 0},
		{"2", "0", 5 * time.Second},
		{" 30 ", "0", 30 * time.Second},
		{"999999", "0", 86400 * time.Second},
		{"soon", "60", 60 * time.Second},
		{"soon", "", 0},
	}
	for _, c := range cases {
		if got := loadSampleInterval(c.env, c.build); got != c.want {
			t.Errorf("loadSampleInterval(%q, %q) = %v, want %v", c.env, c.build, got, c.want)
		}
	}
}
