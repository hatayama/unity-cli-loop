package editorinstall

import (
	"archive/tar"
	"compress/gzip"
	"encoding/json"
	"io"
	"path"
	"strings"

	"github.com/hatayama/unity-cli-loop/dispatcher/internal/nativepath"
)

// Dimension is the kind of game an empty project is set up for.
type Dimension string

const (
	Empty3D Dimension = "3d"
	Empty2D Dimension = "2d"
)

const (
	templateArchiveExtension = ".tgz"
	templatePackageFile      = "package/package.json"
	// templateProjectFolder holds the files of the project. Only a template has it; the rest is as in any package.
	templateProjectFolder = "package/ProjectData~/"
	// templatePackageMaxBytes is far above what the file has, which is a few hundred bytes.
	templatePackageMaxBytes = 1 << 20
)

// emptyTemplateNames are the names of the templates that are empty projects, by what the archives call themselves.
// Why not by file name: Unity has renamed the files several times, while the names inside stayed the same.
// Editors from Unity 6 on have only the second one, which uses the Universal Render Pipeline. Editors before it have
// only the first one for 3D and both for 2D; the first one there is the counterpart of the one for 3D.
var emptyTemplateNames = map[Dimension][]string{
	Empty3D: {"com.unity.template.3d", "com.unity.template.urp-blank"},
	Empty2D: {"com.unity.template.2d", "com.unity.template.universal-2d"},
}

// Template is a project that an Editor brings with it and a new project can start from.
type Template struct {
	// Path is the archive with the template.
	Path        string
	Name        string
	DisplayName string
	Version     string
}

// FindEmptyTemplate returns the empty project for dimension that the Editor with executablePath brings with it. The
// result is false when that Editor has none.
func FindEmptyTemplate(executablePath string, dimension Dimension) (Template, bool) {
	return thisMachine().findEmptyTemplate(executablePath, dimension)
}

// IsTemplate reports whether path is a template a project can be made from: an archive, or a folder with the content of
// one.
func IsTemplate(path string) bool {
	return thisMachine().isTemplate(path)
}

func (m machine) isTemplate(path string) bool {
	if _, isArchive := m.readTemplate(path); isArchive {
		return true
	}
	return m.exists(nativepath.Join(m.goos, path, "package.json")) && m.exists(nativepath.Join(m.goos, path, "ProjectData~"))
}

func (m machine) findEmptyTemplate(executablePath string, dimension Dimension) (Template, bool) {
	templates := map[string]Template{}
	folder := nativepath.Join(m.goos, m.resourcesFolder(executablePath), "PackageManager", "ProjectTemplates")
	for _, fileName := range m.list(folder) {
		if !strings.HasSuffix(fileName, templateArchiveExtension) {
			continue
		}
		if template, isReadable := m.readTemplate(nativepath.Join(m.goos, folder, fileName)); isReadable {
			templates[template.Name] = template
		}
	}
	for _, name := range emptyTemplateNames[dimension] {
		if template, isThere := templates[name]; isThere {
			return template, true
		}
	}
	return Template{}, false
}

// resourcesFolder returns the folder in which the Editor with executablePath keeps its own resources.
func (m machine) resourcesFolder(executablePath string) string {
	editorFolder := executablePath[:strings.LastIndexAny(executablePath, `\/`)+1]
	if m.goos == "darwin" {
		return path.Join(editorFolder, "..", "Resources")
	}
	return nativepath.Join(m.goos, editorFolder, "Data", "Resources")
}

// readTemplate reads what the archive says about itself. The result is false for a file that is not a template.
func (m machine) readTemplate(archivePath string) (Template, bool) {
	file, err := m.open(archivePath)
	if err != nil {
		return Template{}, false
	}
	defer func() { _ = file.Close() }()
	uncompressed, err := gzip.NewReader(file)
	if err != nil {
		return Template{}, false
	}
	files := tar.NewReader(uncompressed)
	var description *templateDescription
	hasProject := false
	// Why it stops at the second of the two: the archives have thousands of files.
	for description == nil || !hasProject {
		header, err := files.Next()
		if err != nil {
			return Template{}, false
		}
		name := path.Clean(header.Name)
		if strings.HasPrefix(name, templateProjectFolder) {
			hasProject = true
		}
		if name != templatePackageFile {
			continue
		}
		description = &templateDescription{}
		if err := json.NewDecoder(io.LimitReader(files, templatePackageMaxBytes)).Decode(description); err != nil {
			return Template{}, false
		}
	}
	return Template{
		Path: archivePath, Name: description.Name, DisplayName: description.DisplayName, Version: description.Version,
	}, true
}

// templateDescription is the part of a template's package.json that says which template it is.
type templateDescription struct {
	Name        string `json:"name"`
	DisplayName string `json:"displayName"`
	Version     string `json:"version"`
}
