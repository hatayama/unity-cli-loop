using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;
using io.github.hatayama.UnityCliLoop.ToolContracts;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor
{
    /// <summary>
    /// Test fixture that verifies UI Element Annotator behavior.
    /// </summary>
    public class UIElementAnnotatorTests
    {
        [Test]
        public void GetAnnotationColorForElement_WhenLabelsAreDifferent_ShouldReturnDifferentColors()
        {
            Color firstColor = UIElementAnnotator.GetAnnotationColorForElement(new UIElementInfo { Label = "A", Type = "Button" });
            Color secondColor = UIElementAnnotator.GetAnnotationColorForElement(new UIElementInfo { Label = "B", Type = "Button" });

            Assert.That(firstColor, Is.Not.EqualTo(secondColor));
        }

        [Test]
        public void GetAnnotationColorForElement_WhenTypeIsDifferentButLabelMatches_ShouldReturnSameColor()
        {
            Color buttonColor = UIElementAnnotator.GetAnnotationColorForElement(new UIElementInfo { Label = "C", Type = "Button" });
            Color draggableColor = UIElementAnnotator.GetAnnotationColorForElement(new UIElementInfo { Label = "C", Type = "Draggable" });

            Assert.That(buttonColor, Is.EqualTo(draggableColor));
        }

        [Test]
        public void GetAnnotationColorForElement_WhenFirstSixteenLabelsAreUsed_ShouldReturnUniqueColors()
        {
            HashSet<string> colorKeys = new();
            for (int i = 0; i < 16; i++)
            {
                string label = ((char)('A' + i)).ToString();
                Color color = UIElementAnnotator.GetAnnotationColorForElement(new UIElementInfo { Label = label, Type = "Button" });

                colorKeys.Add(CreateColorKey(color));
            }

            Assert.That(colorKeys.Count, Is.EqualTo(16));
        }

        [Test]
        public void GetContrastingTextColor_WhenBackgroundIsBright_ShouldReturnDarkText()
        {
            Color textColor = UIElementAnnotator.GetContrastingTextColor(new Color(1f, 0.9f, 0f, 0.95f));

            Assert.That(textColor, Is.EqualTo(new Color(0f, 0f, 0f, 0.95f)));
        }

        [Test]
        public void GetContrastingTextColor_WhenBackgroundIsDark_ShouldReturnLightText()
        {
            Color textColor = UIElementAnnotator.GetContrastingTextColor(new Color(0.15f, 0.55f, 1f, 0.95f));

            Assert.That(textColor, Is.EqualTo(new Color(1f, 1f, 1f, 0.95f)));
        }

        [Test]
        public void GetContrastPartnerColor_WhenColorIsBright_ShouldReturnLightOutlineForDarkText()
        {
            Color outlineColor = UIElementAnnotator.GetContrastPartnerColor(new Color(1f, 0.9f, 0f, 0.95f));

            Assert.That(outlineColor, Is.EqualTo(new Color(1f, 1f, 1f, 0.95f)));
        }

        [Test]
        public void GetContrastPartnerColor_WhenColorIsDark_ShouldReturnDarkOutlineForLightText()
        {
            Color outlineColor = UIElementAnnotator.GetContrastPartnerColor(new Color(0.15f, 0.55f, 1f, 0.95f));

            Assert.That(outlineColor, Is.EqualTo(new Color(0f, 0f, 0f, 0.95f)));
        }

        /// <summary>
        /// Verifies that converting a top-left outline segment to screen space flips its Y coordinates.
        /// </summary>
        [Test]
        public void ConvertTopLeftOutlineSegmentToScreenSegment_ShouldFlipYForCanvasSpace()
        {
            RaycastOutlineSegment inputSegment = new(10f, 20f, 30f, 20f);

            RaycastOutlineSegment screenSegment =
                UIElementAnnotator.ConvertTopLeftOutlineSegmentToScreenSegment(inputSegment, 100f);

            Assert.That(screenSegment.StartX, Is.EqualTo(10f));
            Assert.That(screenSegment.StartY, Is.EqualTo(80f));
            Assert.That(screenSegment.EndX, Is.EqualTo(30f));
            Assert.That(screenSegment.EndY, Is.EqualTo(80f));
        }

        /// <summary>
        /// Verifies that a horizontal outline segment's rect extends both endpoints by half the thickness.
        /// </summary>
        [Test]
        public void CalculateOutlineSegmentRect_WhenHorizontalSegment_ShouldExtendBothEndpoints()
        {
            RaycastOutlineSegment segment = new(10f, 20f, 30f, 20f);

            Rect rect = UIElementAnnotator.CalculateOutlineSegmentRect(segment, 4f);

            Assert.That(rect, Is.EqualTo(new Rect(8f, 18f, 24f, 4f)));
        }

        /// <summary>
        /// Verifies that a vertical outline segment's rect extends both endpoints by half the thickness.
        /// </summary>
        [Test]
        public void CalculateOutlineSegmentRect_WhenVerticalSegment_ShouldExtendBothEndpoints()
        {
            RaycastOutlineSegment segment = new(10f, 20f, 10f, 50f);

            Rect rect = UIElementAnnotator.CalculateOutlineSegmentRect(segment, 4f);

            Assert.That(rect, Is.EqualTo(new Rect(8f, 18f, 4f, 34f)));
        }

        [Test]
        public void CalculateBorderEdgeRects_WhenBoundsAreProvided_ShouldPlaceEdgesInsideTheBounds()
        {
            UIElementAnnotator.BorderEdgeRects edgeRects = UIElementAnnotator.CalculateBorderEdgeRects(
                10f, 20f, 110f, 70f, 2f);

            Assert.That(edgeRects.Top, Is.EqualTo(new Rect(10f, 68f, 100f, 2f)));
            Assert.That(edgeRects.Bottom, Is.EqualTo(new Rect(10f, 20f, 100f, 2f)));
            Assert.That(edgeRects.Left, Is.EqualTo(new Rect(10f, 22f, 2f, 46f)));
            Assert.That(edgeRects.Right, Is.EqualTo(new Rect(108f, 22f, 2f, 46f)));
        }

        [Test]
        public void GetAnnotationBorderColors_WhenAnnotationColorIsProvided_ShouldPutAnnotationColorInTheMiddle()
        {
            Color annotationColor = new(1f, 0.15f, 0.65f, 0.95f);
            UIElementAnnotator.AnnotationBorderColors borderColors =
                UIElementAnnotator.GetAnnotationBorderColors(annotationColor);

            Assert.That(borderColors.Inner, Is.EqualTo(new Color(0f, 0f, 0f, 0.95f)));
            Assert.That(borderColors.Middle, Is.EqualTo(annotationColor));
            Assert.That(borderColors.Outer, Is.EqualTo(new Color(1f, 1f, 1f, 0.95f)));
        }

        [Test]
        public void CreateAnnotationOverlay_WhenElementIsAnnotated_ShouldUseThickerColorBorder()
        {
            List<UIElementInfo> elements = new()            {
                new UIElementInfo
                {
                    Label = "A",
                    Type = "Button",
                    Interaction = "Click",
                    BoundsMinX = 10f,
                    BoundsMinY = 20f,
                    BoundsMaxX = 110f,
                    BoundsMaxY = 70f
                }
            };
            GameObject overlay = UIElementAnnotator.CreateAnnotationOverlay(elements, 1f);

            try
            {
                RectTransform innerTop = overlay.transform.Find("Border_DarkInner_Top").GetComponent<RectTransform>();
                RectTransform colorTop = overlay.transform.Find("Border_ColorMiddle_Top").GetComponent<RectTransform>();
                RectTransform outerTop = overlay.transform.Find("Border_LightOuter_Top").GetComponent<RectTransform>();

                Assert.That(innerTop.sizeDelta.y, Is.EqualTo(2f));
                Assert.That(colorTop.sizeDelta.y, Is.EqualTo(4f));
                Assert.That(outerTop.sizeDelta.y, Is.EqualTo(2f));
            }
            finally
            {
                UIElementAnnotator.DestroyAnnotationOverlay(overlay);
            }
        }

        [Test]
        public void CreateAnnotationOverlay_WhenElementIsAnnotated_ShouldKeepLabelOutlineAwayFromBorder()
        {
            List<UIElementInfo> elements = new()            {
                new UIElementInfo
                {
                    Label = "A",
                    Type = "Button",
                    Interaction = "Click",
                    BoundsMinX = 10f,
                    BoundsMinY = 20f,
                    BoundsMaxX = 110f,
                    BoundsMaxY = 70f
                }
            };
            GameObject overlay = UIElementAnnotator.CreateAnnotationOverlay(elements, 1f);

            try
            {
                RectTransform label = overlay.transform.Find("LabelBg").GetComponent<RectTransform>();

                Assert.That(label.anchoredPosition.y, Is.EqualTo(82f));
            }
            finally
            {
                UIElementAnnotator.DestroyAnnotationOverlay(overlay);
            }
        }

        [Test]
        public void CreateAnnotationOverlay_WhenResolutionScaleIsHalf_ShouldCompensateBorderThickness()
        {
            List<UIElementInfo> elements = new()            {
                new UIElementInfo
                {
                    Label = "A",
                    Type = "Button",
                    Interaction = "Click",
                    BoundsMinX = 10f,
                    BoundsMinY = 20f,
                    BoundsMaxX = 110f,
                    BoundsMaxY = 70f
                }
            };
            GameObject overlay = UIElementAnnotator.CreateAnnotationOverlay(elements, 0.5f);

            try
            {
                RectTransform innerTop = overlay.transform.Find("Border_DarkInner_Top").GetComponent<RectTransform>();
                RectTransform colorTop = overlay.transform.Find("Border_ColorMiddle_Top").GetComponent<RectTransform>();
                RectTransform outerTop = overlay.transform.Find("Border_LightOuter_Top").GetComponent<RectTransform>();
                RectTransform label = overlay.transform.Find("LabelBg").GetComponent<RectTransform>();
                Outline labelOutline = overlay.transform.Find("LabelBg").GetComponent<Outline>();

                Assert.That(innerTop.sizeDelta.y, Is.EqualTo(4f));
                Assert.That(colorTop.sizeDelta.y, Is.EqualTo(8f));
                Assert.That(outerTop.sizeDelta.y, Is.EqualTo(4f));
                Assert.That(label.anchoredPosition.y, Is.EqualTo(94f));
                Assert.That(labelOutline.effectDistance, Is.EqualTo(new Vector2(4f, -4f)));
            }
            finally
            {
                UIElementAnnotator.DestroyAnnotationOverlay(overlay);
            }
        }

        [Test]
        public void GetInteractionForType_WhenTypeIsButton_ShouldReturnClick()
        {
            string interaction = UIElementAnnotator.GetInteractionForType("Button");

            Assert.That(interaction, Is.EqualTo("Click"));
        }

        [Test]
        public void GetInteractionForType_WhenTypeIsSlider_ShouldReturnDrag()
        {
            string interaction = UIElementAnnotator.GetInteractionForType("Slider");

            Assert.That(interaction, Is.EqualTo("Drag"));
        }

        [Test]
        public void GetInteractionForType_WhenTypeIsDraggable_ShouldReturnDrag()
        {
            string interaction = UIElementAnnotator.GetInteractionForType("Draggable");

            Assert.That(interaction, Is.EqualTo("Drag"));
        }

        [Test]
        public void GetInteractionForType_WhenTypeIsDropTarget_ShouldReturnDrop()
        {
            string interaction = UIElementAnnotator.GetInteractionForType("DropTarget");

            Assert.That(interaction, Is.EqualTo("Drop"));
        }

        [Test]
        public void CreateDisplayLabel_WhenElementIsDraggable_ShouldAppendInteraction()
        {
            UIElementInfo element = new()            {
                Label = "B",
                Type = "Draggable",
                Interaction = "Drag"
            };

            string displayLabel = UIElementAnnotator.CreateDisplayLabel(element);

            Assert.That(displayLabel, Is.EqualTo("B / DRAG"));
        }

        // A Game View larger than every bounds the probe tests use, so it keeps them whole.
        private static readonly Vector2 LargeGameView = new Vector2(1000f, 1000f);

        /// <summary>
        /// Verifies that bounds sticking out past the left and top edges of the Game View are probed only in the part
        /// inside it, so the listed click point is one a real pointer can reach.
        /// </summary>
        [Test]
        public void GenerateReachabilityProbePoints_WhenBoundsStickOutOfTheGameView_ShouldProbeOnlyTheVisiblePart()
        {
            Vector2[] points = UIElementAnnotator.GenerateReachabilityProbePoints(-110f, 400f, 90f, 520f, new Vector2(640f, 480f));

            Assert.That(points.Length, Is.EqualTo(9));
            Assert.That(points[0], Is.EqualTo(new Vector2(45f, 440f)));
            for (int i = 0; i < points.Length; i++)
            {
                Assert.That(points[i].x, Is.InRange(0f, 640f), $"probe {i} x");
                Assert.That(points[i].y, Is.InRange(0f, 480f), $"probe {i} y");
            }
        }

        /// <summary>
        /// Verifies that bounds entirely outside the Game View, including bounds that only touch one of its edges
        /// from outside, get no probe point, so the element is not listed.
        /// </summary>
        [TestCase(-90f, 10f, -10f, 50f)]
        [TestCase(10f, 490f, 50f, 530f)]
        [TestCase(-90f, 10f, 0f, 50f)]
        [TestCase(640f, 10f, 720f, 50f)]
        [TestCase(10f, -50f, 50f, 0f)]
        [TestCase(10f, 480f, 50f, 530f)]
        public void GenerateReachabilityProbePoints_WhenBoundsAreOutsideTheGameView_ShouldReturnNoPoint(
            float minX,
            float minY,
            float maxX,
            float maxY)
        {
            Vector2[] points = UIElementAnnotator.GenerateReachabilityProbePoints(
                minX, minY, maxX, maxY, new Vector2(640f, 480f));

            Assert.That(points, Is.Empty);
        }

        /// <summary>
        /// Verifies that reachability probes start with the center followed by the four interior quarter points.
        /// </summary>
        [Test]
        public void GenerateReachabilityProbePoints_WhenBoundsAreProvided_ShouldReturnCenterThenQuarterPoints()
        {
            Vector2[] points = UIElementAnnotator.GenerateReachabilityProbePoints(10f, 20f, 50f, 100f, LargeGameView);

            Assert.That(points.Length, Is.GreaterThanOrEqualTo(5));
            Assert.That(points[0], Is.EqualTo(new Vector2(30f, 60f)));
            Assert.That(points[1], Is.EqualTo(new Vector2(20f, 40f)));
            Assert.That(points[2], Is.EqualTo(new Vector2(40f, 40f)));
            Assert.That(points[3], Is.EqualTo(new Vector2(20f, 80f)));
            Assert.That(points[4], Is.EqualTo(new Vector2(40f, 80f)));
        }

        /// <summary>
        /// Verifies that after the center and quarter points come one point an eighth inside each edge, halfway along
        /// it (left, right, bottom, top), so a strip narrower than a quarter at any edge still gets a probe.
        /// </summary>
        [Test]
        public void GenerateReachabilityProbePoints_WhenBoundsAreProvided_ShouldEndWithOnePointInsideEachEdge()
        {
            Vector2[] points = UIElementAnnotator.GenerateReachabilityProbePoints(0f, 0f, 80f, 160f, LargeGameView);

            Assert.That(points.Length, Is.EqualTo(9));
            Assert.That(points[5], Is.EqualTo(new Vector2(10f, 80f)));
            Assert.That(points[6], Is.EqualTo(new Vector2(70f, 80f)));
            Assert.That(points[7], Is.EqualTo(new Vector2(40f, 20f)));
            Assert.That(points[8], Is.EqualTo(new Vector2(40f, 140f)));
        }

        /// <summary>
        /// Verifies that the first reachability probe is the bounding-box center.
        /// </summary>
        [Test]
        public void GenerateReachabilityProbePoints_WhenBoundsAreProvided_ShouldPutCenterFirst()
        {
            Vector2[] points = UIElementAnnotator.GenerateReachabilityProbePoints(0f, 0f, 8f, 4f, LargeGameView);

            Assert.That(points.Length, Is.GreaterThan(0));
            Assert.That(points[0], Is.EqualTo(new Vector2(4f, 2f)));
        }

        /// <summary>
        /// Verifies that a zero-size bounds still returns every probe point, all collapsed inside the bounds.
        /// </summary>
        [Test]
        public void GenerateReachabilityProbePoints_WhenBoundsHaveZeroSize_ShouldKeepAllPointsInsideBounds()
        {
            Vector2[] points = UIElementAnnotator.GenerateReachabilityProbePoints(7f, 9f, 7f, 9f, LargeGameView);

            Assert.That(points.Length, Is.EqualTo(9));
            for (int i = 0; i < points.Length; i++)
            {
                Assert.That(points[i], Is.EqualTo(new Vector2(7f, 9f)));
            }
        }

        private static string CreateColorKey(Color color)
        {
            return $"{color.r:F3}:{color.g:F3}:{color.b:F3}:{color.a:F3}";
        }
    }
}
