package automation

import (
	"fmt"
	"image"
	"image/color"
	"image/png"
	"os"
)

// The check scene's overlay marks (Assets/Scenes/GameViewCaptureCheckScene.unity), in pixels from the capture's
// corners. A Screen Space Overlay canvas at a constant pixel size keeps them the same in every capture size.
const (
	captureMarkMargin      = 20
	captureRedMarkSize     = 100
	captureGreenMarkWidth  = 160
	captureGreenMarkHeight = 60
	// minimumTimelineMarkPixels is how many pixels of each mark the recording's timeline sheet must show. Its
	// frames are scaled down, so it is far below one mark's full area.
	minimumTimelineMarkPixels = 100
)

// checkCaptureMarks fails unless the capture at path is width x height and shows the check scene: the red mark at
// the top-right corner and no further left, the green mark at the bottom-left corner, and a rendered background.
// A black frame, a missing overlay, or a frame laid out for another size each move or remove a mark.
func checkCaptureMarks(path string, width int, height int) error {
	capture, err := decodePNG(path)
	if err != nil {
		return err
	}
	if capture.Bounds().Dx() != width || capture.Bounds().Dy() != height {
		return fmt.Errorf("image file is %dx%d, want %dx%d", capture.Bounds().Dx(), capture.Bounds().Dy(), width, height)
	}

	redCenter := image.Pt(width-captureMarkMargin-captureRedMarkSize/2, captureMarkMargin+captureRedMarkSize/2)
	if !isMarkRed(capture.At(redCenter.X, redCenter.Y)) {
		return fmt.Errorf("no red mark at %v: the frame is black, upside down, misses the overlay UI, or is laid out for another size", redCenter)
	}
	pastRedMark := image.Pt(width-captureMarkMargin-captureRedMarkSize-10, redCenter.Y)
	if isMarkRed(capture.At(pastRedMark.X, pastRedMark.Y)) {
		return fmt.Errorf("the red mark reaches %v: the overlay UI is laid out for another size", pastRedMark)
	}
	greenCenter := image.Pt(captureMarkMargin+captureGreenMarkWidth/2, height-captureMarkMargin-captureGreenMarkHeight/2)
	if !isMarkGreen(capture.At(greenCenter.X, greenCenter.Y)) {
		return fmt.Errorf("no green mark at %v: the frame is cut off or laid out for another size", greenCenter)
	}
	sky := image.Pt(width/2, height/4)
	if isNearBlack(capture.At(sky.X, sky.Y)) {
		return fmt.Errorf("the background at %v is black: the cameras did not render", sky)
	}
	return nil
}

// checkTimelineSheetMarks fails unless the recording's timeline sheet shows both marks with the red one above and to
// the right of the green one, as in the check scene. A black recording, one without the overlay UI, and one whose
// frames are upside down or mirrored each fail. Every tile lays out its frame the same way, so the marks' average
// positions keep that order however many tiles the sheet has.
func checkTimelineSheetMarks(path string) error {
	sheet, err := decodePNG(path)
	if err != nil {
		return err
	}
	red, green := countMarkPixels(sheet)
	if red.count < minimumTimelineMarkPixels || green.count < minimumTimelineMarkPixels {
		return fmt.Errorf("the timeline sheet shows %d red and %d green mark pixels, want at least %d of each: the recorded frames are black or miss the overlay UI", red.count, green.count, minimumTimelineMarkPixels)
	}
	redCenter := red.center()
	greenCenter := green.center()
	if redCenter.Y >= greenCenter.Y || redCenter.X <= greenCenter.X {
		return fmt.Errorf("the timeline sheet shows the red mark around %v and the green mark around %v, want red above and right of green: the recorded frames are upside down or mirrored", redCenter, greenCenter)
	}
	return nil
}

// markPixels counts one mark's pixels and sums their coordinates, so the mark's average position can be compared
// with the other mark's.
type markPixels struct {
	count int
	sumX  int
	sumY  int
}

func (pixels *markPixels) add(x int, y int) {
	pixels.count++
	pixels.sumX += x
	pixels.sumY += y
}

// center is the mark's average position. The caller checks count is positive first.
func (pixels markPixels) center() image.Point {
	return image.Pt(pixels.sumX/pixels.count, pixels.sumY/pixels.count)
}

func countMarkPixels(sheet image.Image) (markPixels, markPixels) {
	red := markPixels{}
	green := markPixels{}
	bounds := sheet.Bounds()
	for y := bounds.Min.Y; y < bounds.Max.Y; y++ {
		for x := bounds.Min.X; x < bounds.Max.X; x++ {
			pixel := sheet.At(x, y)
			if isMarkRed(pixel) {
				red.add(x, y)
			} else if isMarkGreen(pixel) {
				green.add(x, y)
			}
		}
	}
	return red, green
}

func decodePNG(path string) (image.Image, error) {
	file, err := os.Open(path)
	if err != nil {
		return nil, fmt.Errorf("capture file %s cannot be opened: %v", path, err)
	}
	defer func() { _ = file.Close() }()
	decoded, err := png.Decode(file)
	if err != nil {
		return nil, fmt.Errorf("capture file %s is not a readable PNG: %v", path, err)
	}
	return decoded, nil
}

func isMarkRed(pixel color.Color) bool {
	value := color.NRGBAModel.Convert(pixel).(color.NRGBA)
	return value.R >= 200 && value.G <= 60 && value.B <= 60
}

func isMarkGreen(pixel color.Color) bool {
	value := color.NRGBAModel.Convert(pixel).(color.NRGBA)
	return value.G >= 200 && value.R <= 60 && value.B <= 60
}

func isNearBlack(pixel color.Color) bool {
	value := color.NRGBAModel.Convert(pixel).(color.NRGBA)
	return value.R <= 10 && value.G <= 10 && value.B <= 10
}
