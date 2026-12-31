package editorsetup

import (
	"bytes"
	"context"
	"encoding/json"
	"fmt"
	"io"
	"net/http"
	"net/url"
	"slices"
	"strings"

	"github.com/hatayama/unity-cli-loop/dispatcher/internal/editorinstall"
)

const (
	// answerLimit is far more than the service sends for the few releases asked for.
	answerLimit = 32 << 20
	// newestReleaseCount is how many of the last releases the newest one is looked for in. Why not only the last: fixes
	// for an older line come out between those for the newest.
	newestReleaseCount = 25
	modulesFileName    = "modules.json"
)

// release is an Editor that Unity offers for this machine.
type release struct {
	version string
	address string
	// integrity is the name of a hash algorithm, a dash, and the hash in base64.
	integrity      string
	downloadBytes  int64
	installedBytes int64
	// modules is the list of modules in the form Unity Hub keeps beside an Editor. Without it the Hub offers none.
	modules []byte
}

// offeredRelease is a release as Unity's release service describes it.
type offeredRelease struct {
	Version   string `json:"version"`
	Downloads []struct {
		URL           string          `json:"url"`
		Type          string          `json:"type"`
		Architecture  string          `json:"architecture"`
		Integrity     string          `json:"integrity"`
		DownloadSize  offeredSize     `json:"downloadSize"`
		InstalledSize offeredSize     `json:"installedSize"`
		Modules       []offeredModule `json:"modules"`
	} `json:"downloads"`
}

// offeredSize is a number of bytes.
type offeredSize struct {
	Value int64 `json:"value"`
}

type offeredModule struct {
	ID            string      `json:"id"`
	Name          string      `json:"name"`
	Description   string      `json:"description"`
	Category      string      `json:"category"`
	URL           string      `json:"url"`
	Integrity     string      `json:"integrity"`
	DownloadSize  offeredSize `json:"downloadSize"`
	InstalledSize offeredSize `json:"installedSize"`
	Hidden        bool        `json:"hidden"`
	PreSelected   bool        `json:"preSelected"`
	Destination   string      `json:"destination"`
	// Command is how to start a module that is a program of its own.
	Command string `json:"cmd"`
	Rename  struct {
		From string `json:"from"`
		To   string `json:"to"`
	} `json:"extractedPathRename"`
	Eula []struct {
		URL     string `json:"url"`
		Label   string `json:"label"`
		Message string `json:"message"`
	} `json:"eula"`
	SubModules []offeredModule `json:"subModules"`
}

// findRelease asks Unity for the release of version, or for the newest one with long-term support when it is empty.
func (s setup) findRelease(ctx context.Context, version string) (release, error) {
	query := url.Values{"platform": {s.packaging.platform}, "architecture": {s.architecture}}
	if version == "" {
		query.Set("stream", "LTS")
		query.Set("order", "RELEASE_DATE_DESC")
		query.Set("limit", fmt.Sprint(newestReleaseCount))
	} else {
		query.Set("version", version)
	}
	offered, err := s.askReleaseService(ctx, query)
	if err != nil {
		if ctx.Err() != nil {
			return release{}, interruptedError(version, ctx.Err())
		}
		return release{}, releaseServiceError(version, err)
	}
	if version == "" {
		slices.SortStableFunc(offered, func(left offeredRelease, right offeredRelease) int {
			return editorinstall.CompareVersions(right.Version, left.Version)
		})
	}
	for _, candidate := range offered {
		// Why compare: the service also answers with versions that only begin with the one asked for.
		if version != "" && candidate.Version != version || !folderNamePattern.MatchString(candidate.Version) {
			continue
		}
		if found, isThere, err := s.packageOf(candidate); isThere || err != nil {
			return found, err
		}
	}
	return release{}, notOfferedError(version)
}

func (s setup) askReleaseService(ctx context.Context, query url.Values) ([]offeredRelease, error) {
	ctx, cancel := context.WithTimeout(ctx, s.silenceLimit)
	defer cancel()
	request, err := http.NewRequestWithContext(ctx, http.MethodGet, s.releaseServiceURL+"?"+query.Encode(), nil)
	if err != nil {
		return nil, err
	}
	response, err := s.client.Do(request)
	if err != nil {
		return nil, err
	}
	defer func() { _ = response.Body.Close() }()
	if response.StatusCode != http.StatusOK {
		return nil, fmt.Errorf("the release service answered %s", response.Status)
	}
	var answer struct {
		Results []offeredRelease `json:"results"`
	}
	if err := json.NewDecoder(io.LimitReader(response.Body, answerLimit)).Decode(&answer); err != nil {
		return nil, fmt.Errorf("read the answer of the release service: %w", err)
	}
	return answer.Results, nil
}

// packageOf returns the installer package of a release for this machine. The result is false when it has none.
func (s setup) packageOf(offered offeredRelease) (release, bool, error) {
	for _, download := range offered.Downloads {
		if download.Architecture != s.architecture || download.Type != s.packaging.packageType {
			continue
		}
		address, err := url.Parse(download.URL)
		isUsable := err == nil && address.Scheme == "https" && download.DownloadSize.Value > 0 && download.InstalledSize.Value > 0
		if !isUsable {
			return release{}, false, releaseServiceError(offered.Version,
				fmt.Errorf("the release service gave no usable address or no sizes: %q", download.URL))
		}
		modules, err := hubModules(download.Modules)
		if err != nil {
			return release{}, false, err
		}
		return release{
			version:        offered.Version,
			address:        download.URL,
			integrity:      download.Integrity,
			downloadBytes:  download.DownloadSize.Value,
			installedBytes: download.InstalledSize.Value,
			modules:        modules,
		}, true, nil
	}
	return release{}, false, nil
}

// hubModule is a module as Unity Hub keeps it in modules.json.
type hubModule struct {
	ID            string `json:"id"`
	Name          string `json:"name"`
	Description   string `json:"description"`
	Category      string `json:"category"`
	DownloadURL   string `json:"downloadUrl"`
	DownloadSize  int64  `json:"downloadSize"`
	InstalledSize int64  `json:"installedSize"`
	Visible       bool   `json:"visible"`
	Selected      bool   `json:"selected"`
	Destination   string `json:"destination"`
	Parent        string `json:"parent"`
	Sync          string `json:"sync"`
	EulaURL       string `json:"eulaUrl1"`
	EulaLabel     string `json:"eulaLabel1"`
	EulaMessage   string `json:"eulaMessage"`
	RenameTo      string `json:"renameTo"`
	RenameFrom    string `json:"renameFrom"`
	Preselected   bool   `json:"preselected"`
	Checksum      string `json:"checksum,omitempty"`
	Arguments     string `json:"cmd,omitempty"`
}

// hubModules returns the content of modules.json for the modules of a release, none of them installed.
func hubModules(offered []offeredModule) ([]byte, error) {
	var content bytes.Buffer
	encoder := json.NewEncoder(&content)
	encoder.SetEscapeHTML(false)
	encoder.SetIndent("", "  ")
	err := encoder.Encode(appendHubModules([]hubModule{}, offered, ""))
	return content.Bytes(), err
}

// appendHubModules adds modules and those inside them. The Hub keeps them in one list, each with the name of the module
// it is inside of.
func appendHubModules(list []hubModule, offered []offeredModule, parent string) []hubModule {
	for _, module := range offered {
		entry := hubModule{
			ID:            module.ID,
			Name:          module.Name,
			Description:   module.Description,
			Category:      hubCategory(module.Category),
			DownloadURL:   module.URL,
			DownloadSize:  module.DownloadSize.Value,
			InstalledSize: module.InstalledSize.Value,
			Visible:       !module.Hidden,
			Destination:   module.Destination,
			Parent:        parent,
			RenameTo:      module.Rename.To,
			RenameFrom:    module.Rename.From,
			Preselected:   module.PreSelected,
			Checksum:      module.Integrity,
			// The Hub puts the program in front itself.
			Arguments: strings.TrimPrefix(module.Command, `"{FILENAME}" `),
		}
		if module.Hidden {
			// The Hub does not show such a module, and selects it together with this one.
			entry.Sync = parent
		}
		if len(module.Eula) > 0 {
			entry.EulaURL, entry.EulaLabel, entry.EulaMessage = module.Eula[0].URL, module.Eula[0].Label, module.Eula[0].Message
		}
		list = appendHubModules(append(list, entry), module.SubModules, module.ID)
	}
	return list
}

// hubCategory returns the heading the Hub shows a module under.
func hubCategory(category string) string {
	switch category {
	case "PLATFORM":
		return "Platforms"
	case "LANGUAGE_PACK":
		return "Language packs (Preview)"
	case "DOCUMENTATION":
		return "Documentation"
	case "DEV_TOOL", "PLUGIN":
		return "Dev tools"
	default:
		return category
	}
}
