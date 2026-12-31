package editorinstall

import (
	"archive/tar"
	"bytes"
	"compress/gzip"
	"testing"
)

// templateArchive is a template the way Unity packs one: other files come before the one that names the template.
func templateArchive(t *testing.T, packageJSON string) string {
	t.Helper()
	var archive bytes.Buffer
	compressed := gzip.NewWriter(&archive)
	files := tar.NewWriter(compressed)
	for _, file := range [][2]string{
		{"package/ProjectData~/Packages/manifest.json", `{"name":"not the template"}`},
		{"package/package.json", packageJSON},
	} {
		if err := files.WriteHeader(&tar.Header{Name: file[0], Mode: 0o644, Size: int64(len(file[1]))}); err != nil {
			t.Fatal(err)
		}
		if _, err := files.Write([]byte(file[1])); err != nil {
			t.Fatal(err)
		}
	}
	if err := files.Close(); err != nil {
		t.Fatal(err)
	}
	if err := compressed.Close(); err != nil {
		t.Fatal(err)
	}
	return archive.String()
}

func TestFindEmptyTemplateKnowsWhereEachPlatformKeepsThem(t *testing.T) {
	// Verifies on every platform that the template is found from the path of the Editor's executable alone.
	folders := map[string][2]string{
		"darwin": {
			"/Volumes/Work/Renamed Unity.app/Contents/MacOS/Unity",
			"/Volumes/Work/Renamed Unity.app/Contents/Resources/PackageManager/ProjectTemplates/",
		},
		"windows": {
			`D:\Unity Editors\6000.7.0f1\Editor\Unity.exe`,
			`D:\Unity Editors\6000.7.0f1\Editor\Data\Resources\PackageManager\ProjectTemplates\`,
		},
		"linux": {
			"/mnt/work/6000.7.0f1/Editor/Unity",
			"/mnt/work/6000.7.0f1/Editor/Data/Resources/PackageManager/ProjectTemplates/",
		},
	}
	for goos, paths := range folders {
		t.Run(goos, func(t *testing.T) {
			archivePath := paths[1] + "com.unity.template.urp-blank-17.3.2.tgz"
			files := map[string]string{
				archivePath: templateArchive(t, `{"name":"com.unity.template.urp-blank","displayName":"3D URP","version":"17.3.2"}`),
			}

			got, found := machineWithFolders(goos, files).findEmptyTemplate(paths[0], Empty3D)

			want := Template{Path: archivePath, Name: "com.unity.template.urp-blank", DisplayName: "3D URP", Version: "17.3.2"}
			if !found || got != want {
				t.Fatalf("found=%v %+v, want %+v", found, got, want)
			}
		})
	}
}

func TestFindEmptyTemplateChoosesByTheNameInsideTheArchive(t *testing.T) {
	// Verifies which template each kind of project gets, with the file names and the names inside that the Editors of
	// each generation really have. The high definition template is never taken for the ordinary 3D one.
	generations := map[string]struct {
		archives map[string]string
		want3D   string
		want2D   string
	}{
		"2022.3": {
			archives: map[string]string{
				"com.unity.template.2d-7.0.4.tgz":           "com.unity.template.2d",
				"com.unity.template.3d-8.1.3.tgz":           "com.unity.template.3d",
				"com.unity.template.universal-2d-2.1.3.tgz": "com.unity.template.universal-2d",
			},
			want3D: "com.unity.template.3d",
			want2D: "com.unity.template.2d",
		},
		"6000.0": {
			archives: map[string]string{
				"com.unity.template.2d-cross-platform-5.1.0.tgz":   "com.unity.template.universal-2d",
				"com.unity.template.3d-cross-platform-17.0.12.tgz": "com.unity.template.urp-blank",
				"com.unity.template.3d-high-end-17.0.6.tgz":        "com.unity.template.hdrp-blank",
			},
			want3D: "com.unity.template.urp-blank",
			want2D: "com.unity.template.universal-2d",
		},
		"only high definition": {
			archives: map[string]string{"com.unity.template.3d-high-end-17.0.6.tgz": "com.unity.template.hdrp-blank"},
		},
	}
	const folder = "/opt/unity/Editor/Data/Resources/PackageManager/ProjectTemplates/"
	for name, generation := range generations {
		t.Run(name, func(t *testing.T) {
			files := map[string]string{folder + "readme.txt": "", folder + "broken.tgz": "not an archive"}
			for fileName, templateName := range generation.archives {
				files[folder+fileName] = templateArchive(t, `{"name":"`+templateName+`"}`)
			}
			for dimension, want := range map[Dimension]string{Empty3D: generation.want3D, Empty2D: generation.want2D} {
				got, found := machineWithFolders("linux", files).findEmptyTemplate("/opt/unity/Editor/Unity", dimension)
				if found != (want != "") || got.Name != want {
					t.Fatalf("%s: found=%v name=%q, want %q", dimension, found, got.Name, want)
				}
			}
		})
	}
}
