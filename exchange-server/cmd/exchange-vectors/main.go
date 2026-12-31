// Command exchange-vectors generates the conformance vectors of DEVICE-EXCHANGE (ticket 205 T-1): the
// frames of the server wire and the records of section 6, produced by running the REAL exchange server
// against a scripted client with an injected clock, id source and random source.
//
//	go run ./cmd/exchange-vectors -out testdata/vectors          write the files
//	go run ./cmd/exchange-vectors -check -out testdata/vectors   regenerate and compare with what is there
//	go run ./cmd/exchange-vectors -settings                       print the separate 1.12 settings transcript
//	go run ./cmd/exchange-vectors -settings-sealed                print the separate 1.28 sealed settings transcript
//	go run ./cmd/exchange-vectors -notes                          print the separate 1.13 notes-sync transcript
//	go run ./cmd/exchange-vectors -schedule                       print the separate 1.15 schedule-routing transcript
//	go run ./cmd/exchange-vectors -command                        print the separate 1.18 command-routing transcript
//	go run ./cmd/exchange-vectors -tickets                        print the separate 1.21 sealed-ticket transcript
//	go run ./cmd/exchange-vectors -files                          print the separate 1.36 sealed file-transfer transcript
//	go run ./cmd/exchange-vectors -file-resume [-commit <sha>]    print the separate 1.45 file-resume transcript (items JC-JF)
//	go run ./cmd/exchange-vectors -circle                         print the separate 1.43 personal access circle transcript
//	go run ./cmd/exchange-vectors -admin-ey [-commit <sha>]       print the separate 1.12 extended administration transcript (item EY)
//	go run ./cmd/exchange-vectors -ws-negatives [-commit <sha>]   print the separate 1.11 WebSocket refusal vectors and tables (item EC)
//	go run ./cmd/exchange-vectors -listeners-full [-commit <sha>] print the separate 1.38 listenersFull transcript, two vectors (item IF)
//	go run ./cmd/exchange-vectors -broadcast-listeners [-commit <sha>] print the separate 1.58 broadcast-listeners transcript (item KA)
//	go run ./cmd/exchange-vectors -replaced-control-stream [-commit <sha>] print the separate 1.41 replaced-control-stream transcript (items IJ-IL)
//
// -settings, -settings-sealed, -notes, -schedule, -command, -tickets, -files, -file-resume, -circle, -admin-ey, -ws-negatives, -listeners-full, -broadcast-listeners and -replaced-control-stream each print one separate file to standard output and write nothing
// else: they never touch the adopted 1.1 corpus in -out, ignore -check and -out, and are not combined with each other.
//
// The generator is the only author of these files: a hand edit is detected by the hash in PROVENANCE.txt,
// and regenerating is the only way to change them. They are developer artifacts and do not ship.
//
// -check prints ONE verdict line (CHECK-VERDICT): `exchange-vectors: PASS` when the files on disk are
// byte for byte what the code generates now and PROVENANCE.txt names their hashes, `FAIL` with the
// first difference otherwise; exit 0 pass, 1 differ, 2 could not verify (no files, a generator error).
package main

import (
	"flag"
	"fmt"
	"io"
	"os"
	"path/filepath"
)

func main() { os.Exit(run(os.Args[1:], os.Stdout, os.Stderr)) }

func run(args []string, stdout, stderr io.Writer) int {
	fs := flag.NewFlagSet("exchange-vectors", flag.ContinueOnError)
	fs.SetOutput(stderr)
	out := fs.String("out", filepath.Join("testdata", "vectors"), "the directory the vectors are written to, or checked in")
	commit := fs.String("commit", "", "the commit the generator ran at, recorded in PROVENANCE.txt (git rev-parse HEAD)")
	check := fs.Bool("check", false, "regenerate and compare with the files in -out instead of writing")
	settings := fs.Bool("settings", false, "print the settings-standard transcript without changing the adopted 1.1 corpus")
	settingsSealed := fs.Bool("settings-sealed", false, "print the sealed settings-standard transcript (DEVICE-EXCHANGE 1.28) without changing the adopted 1.1 corpus")
	notes := fs.Bool("notes", false, "print the notes-sync transcript (DEVICE-EXCHANGE 1.13) without changing the adopted 1.1 corpus")
	schedule := fs.Bool("schedule", false, "print the schedule-routing transcript (DEVICE-EXCHANGE 1.15) without changing the adopted 1.1 corpus")
	command := fs.Bool("command", false, "print the command-routing transcript (DEVICE-EXCHANGE 1.18) without changing the adopted 1.1 corpus")
	tickets := fs.Bool("tickets", false, "print the sealed-ticket transcript (DEVICE-EXCHANGE 1.21) without changing the adopted 1.1 corpus")
	filesFlag := fs.Bool("files", false, "print the sealed file-transfer transcript (DEVICE-EXCHANGE 1.36) without changing the adopted 1.1 corpus")
	fileResumeFlag := fs.Bool("file-resume", false, "print the resumable file-transfer transcript (DEVICE-EXCHANGE 1.45 items JC-JF) without changing the adopted 1.1 corpus")
	circleFlag := fs.Bool("circle", false, "print the personal access circle transcript (DEVICE-EXCHANGE 1.43) without changing the adopted 1.1 corpus")
	adminEY := fs.Bool("admin-ey", false, "print the extended administration transcript (DEVICE-EXCHANGE 1.12 item EY) without changing the adopted 1.1 corpus")
	wsNegatives := fs.Bool("ws-negatives", false, "print the WebSocket refusal transcripts and tables (DEVICE-EXCHANGE 1.11 item EC) without changing the adopted 1.1 corpus")
	listenersFull := fs.Bool("listeners-full", false, "print the listenersFull transcript, two vectors (DEVICE-EXCHANGE 1.38 item IF) without changing the adopted 1.1 corpus")
	broadcastListeners := fs.Bool("broadcast-listeners", false, "print the broadcast-listeners transcript (DEVICE-EXCHANGE 1.58 item KA) without changing the adopted 1.1 corpus")
	replacedControlStream := fs.Bool("replaced-control-stream", false, "print the replaced-control-stream transcript (DEVICE-EXCHANGE 1.41 items IJ-IL) without changing the adopted 1.1 corpus")
	if err := fs.Parse(args); err != nil {
		return 2
	}
	asked := 0
	for _, on := range []bool{*settings, *settingsSealed, *notes, *schedule, *command, *tickets, *filesFlag, *fileResumeFlag, *circleFlag, *adminEY, *wsNegatives, *listenersFull, *broadcastListeners, *replacedControlStream} {
		if on {
			asked++
		}
	}
	if asked > 1 {
		fmt.Fprintln(stderr, "-settings, -settings-sealed, -notes, -schedule, -command, -tickets, -files, -file-resume, -circle, -admin-ey, -ws-negatives, -listeners-full, -broadcast-listeners and -replaced-control-stream each print one transcript: ask for one of them")
		return 2
	}
	if asked == 1 {
		name, generateOne := "settings", generateSettingsTranscript
		if *settingsSealed {
			name, generateOne = "settings-sealed", generateSettingsSealedTranscript
		}
		if *notes {
			name, generateOne = "notes", generateNotesTranscript
		}
		if *schedule {
			name, generateOne = "schedule", generateScheduleTranscript
		}
		if *command {
			name, generateOne = "command", generateCommandTranscript
		}
		if *tickets {
			name, generateOne = "tickets", generateTicketTranscript
		}
		if *filesFlag {
			name, generateOne = "files", generateFilesTranscript
		}
		if *fileResumeFlag {
			name, generateOne = "file-resume", func() ([]byte, error) { return generateFileResumeTranscript(*commit) }
		}
		if *circleFlag {
			name, generateOne = "circle", generateCircleTranscript
		}
		if *adminEY {
			name, generateOne = "admin-ey", func() ([]byte, error) { return generateAdminEYTranscript(*commit) }
		}
		if *wsNegatives {
			name, generateOne = "ws-negatives", func() ([]byte, error) { return generateWSNegativesTranscript(*commit) }
		}
		if *listenersFull {
			name, generateOne = "listeners-full", func() ([]byte, error) { return generateListenersFullTranscript(*commit) }
		}
		if *broadcastListeners {
			name, generateOne = "broadcast-listeners", func() ([]byte, error) { return generateBroadcastListenersTranscript(*commit) }
		}
		if *replacedControlStream {
			name, generateOne = "replaced-control-stream", func() ([]byte, error) { return generateReplacedControlStreamTranscript(*commit) }
		}
		data, err := generateOne()
		if err != nil {
			fmt.Fprintf(stderr, "%s transcript: %v\n", name, err)
			return 2
		}
		_, err = stdout.Write(data)
		if err != nil {
			fmt.Fprintf(stderr, "%s transcript: %v\n", name, err)
			return 2
		}
		return 0
	}
	files, err := generate(*commit)
	if err == nil {
		err = closeErr
	}
	if err != nil {
		fmt.Fprintf(stdout, "exchange-vectors: COULD NOT VERIFY - the generator failed: %v\n", err)
		return 2
	}
	if !*check {
		if err := os.MkdirAll(*out, 0o755); err != nil {
			fmt.Fprintf(stderr, "%v\n", err)
			return 2
		}
		for name, b := range files {
			if err := os.WriteFile(filepath.Join(*out, name), b, 0o644); err != nil {
				fmt.Fprintf(stderr, "%v\n", err)
				return 2
			}
		}
		fmt.Fprintf(stdout, "exchange-vectors: wrote %d files to %s\n", len(files), *out)
		return 0
	}
	disk := map[string][]byte{}
	for _, name := range append(append([]string(nil), hashedFiles...), provenanceFileName) {
		b, err := os.ReadFile(filepath.Join(*out, name))
		if err != nil {
			fmt.Fprintf(stdout, "exchange-vectors: COULD NOT VERIFY - %v\n", err)
			return 2
		}
		disk[name] = b
	}
	for _, name := range hashedFiles {
		if string(disk[name]) != string(files[name]) {
			fmt.Fprintf(stdout, "exchange-vectors: FAIL - %s is not what the generator produces now (regenerate with: go run ./cmd/exchange-vectors -out %s)\n", name, *out)
			return 1
		}
	}
	if err := checkProvenance(disk, string(disk[provenanceFileName])); err != nil {
		fmt.Fprintf(stdout, "exchange-vectors: FAIL - %v\n", err)
		return 1
	}
	fmt.Fprintln(stdout, "exchange-vectors: PASS (4 files, byte for byte, hashes in PROVENANCE.txt)")
	return 0
}
