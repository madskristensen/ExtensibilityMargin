using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using ExtensibilityMargin;
using Microsoft.VisualStudio.PlatformUI;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Microsoft.VisualStudio.Text.Classification;
using Microsoft.VisualStudio.Text.Editor;
using Microsoft.VisualStudio.Text.Projection;
using Microsoft.VisualStudio.Text.Tagging;
using Moq;

namespace ExtensibilityMargin.Tests
{
    [TestClass]
    public class MarginLifecycleTests
    {
        [STATestMethod]
        public void HiddenMarginDoesNotAcquireClassifiersAndDisposesIdempotently()
        {
            var view = new Mock<IWpfTextView>();
            var caret = new Mock<ITextCaret>();
            var graph = new Mock<IBufferGraph>();
            view.SetupGet(v => v.Caret).Returns(caret.Object);
            view.SetupGet(v => v.BufferGraph).Returns(graph.Object);
            view.SetupGet(v => v.VisualElement).Returns(new Grid());
            var classifiers = new Mock<IViewClassifierAggregatorService>(MockBehavior.Strict);
            var buffers = new Mock<IClassifierAggregatorService>(MockBehavior.Strict);
            var tags = new Mock<IViewTagAggregatorFactoryService>(MockBehavior.Strict);
            var margin = new BottomMargin(view.Object, classifiers.Object, buffers.Object, tags.Object);
            try
            {
                Assert.IsFalse(margin.IsVisible);
                margin.Dispose();
                margin.Dispose();
                Assert.ThrowsExactly<ObjectDisposedException>(() => _ = margin.VisualElement);
                Assert.ThrowsExactly<ObjectDisposedException>(() => _ = margin.MarginSize);
                Assert.ThrowsExactly<ObjectDisposedException>(() => _ = margin.Enabled);
                view.VerifyRemove(v => v.Closed -= It.IsAny<EventHandler>(), Times.Once);
                caret.VerifyRemove(c => c.PositionChanged -= It.IsAny<EventHandler<CaretPositionChangedEventArgs>>(), Times.Once);
                graph.VerifyRemove(g => g.GraphBuffersChanged -= It.IsAny<EventHandler<GraphBuffersChangedEventArgs>>(), Times.Once);
                graph.VerifyRemove(g => g.GraphBufferContentTypeChanged -= It.IsAny<EventHandler<GraphBufferContentTypeChangedEventArgs>>(), Times.Once);
                classifiers.VerifyNoOtherCalls();
                buffers.VerifyNoOtherCalls();
                tags.VerifyNoOtherCalls();
            }
            finally
            {
                margin.Dispose();
            }
        }

        [STATestMethod]
        public void ClosingViewDisposesMarginWithoutCreatingEditorServices()
        {
            var view = new Mock<IWpfTextView>();
            view.SetupGet(v => v.Caret).Returns(Mock.Of<ITextCaret>());
            view.SetupGet(v => v.BufferGraph).Returns(Mock.Of<IBufferGraph>());
            view.SetupGet(v => v.VisualElement).Returns(new Grid());
            using var margin = new BottomMargin(view.Object,
                Mock.Of<IViewClassifierAggregatorService>(), Mock.Of<IClassifierAggregatorService>(), Mock.Of<IViewTagAggregatorFactoryService>());

            view.Raise(v => v.Closed += null, EventArgs.Empty);

            Assert.ThrowsExactly<ObjectDisposedException>(() => _ = margin.VisualElement);
        }

        [STATestMethod]
        public void MarginTextTracksEnvironmentFontAndToolWindowTextColor()
        {
            var font = new FontFamily("Segoe UI");
            var updatedFont = new FontFamily("Arial");
            var foreground = new SolidColorBrush(Colors.DarkBlue);
            var updatedForeground = new SolidColorBrush(Colors.DarkRed);
            var parent = new Grid();
            parent.Resources[VsFonts.EnvironmentFontFamilyKey] = font;
            parent.Resources[VsFonts.EnvironmentFontSizeKey] = 12.0;
            parent.Resources[EnvironmentColors.ToolWindowTextBrushKey] = foreground;
            var control = new TextControl("Content type", "CSharp");
            parent.Children.Add(control);
            parent.Measure(new Size(400, 40));
            parent.Arrange(new Rect(0, 0, 400, 40));

            Assert.AreEqual(font, control.FontFamily);
            Assert.AreEqual(12.0, control.FontSize);
            Assert.AreSame(foreground, control.Foreground);
            Assert.AreSame(foreground, ((TextBlock)control.Content).Foreground);
            Assert.AreEqual(TextFormattingMode.Display, TextOptions.GetTextFormattingMode(control));

            parent.Resources[VsFonts.EnvironmentFontFamilyKey] = updatedFont;
            parent.Resources[VsFonts.EnvironmentFontSizeKey] = 14.0;
            parent.Resources[EnvironmentColors.ToolWindowTextBrushKey] = updatedForeground;

            Assert.AreEqual(updatedFont, control.FontFamily);
            Assert.AreEqual(14.0, control.FontSize);
            Assert.AreSame(updatedForeground, control.Foreground);
            Assert.AreSame(updatedForeground, ((TextBlock)control.Content).Foreground);
        }

        [STATestMethod]
        public void MarginHoverMatchesNativeMarginStyle()
        {
            var control = new TextControl("Content type", "Markdown");
            control.ApplyTemplate();

            var border = control.Template.FindName("Border", control) as Border;
            Assert.IsNotNull(border);
            Assert.AreEqual(new CornerRadius(4), border.CornerRadius);
            Assert.AreEqual(new Thickness(0), border.Margin);
            Assert.AreEqual(new Thickness(4, 2, 4, 2), border.Padding);

            var mouseOver = control.Template.Triggers.OfType<Trigger>()
                .Single(trigger => trigger.Property == UIElement.IsMouseOverProperty);
            var backgroundSetter = mouseOver.Setters.OfType<Setter>()
                .Single(setter => setter.TargetName == "Border" && setter.Property == Border.BackgroundProperty);
            var foregroundSetter = mouseOver.Setters.OfType<Setter>()
                .Single(setter => setter.TargetName == "ContentPresenter" && setter.Property == TextElement.ForegroundProperty);

            Assert.AreEqual(EnvironmentColors.CommandBarMouseOverBackgroundGradientBrushKey,
                ((DynamicResourceExtension)backgroundSetter.Value).ResourceKey);
            Assert.AreEqual(EnvironmentColors.CommandBarTextHoverBrushKey,
                ((DynamicResourceExtension)foregroundSetter.Value).ResourceKey);
        }

        [STATestMethod]
        public void MarginTextAlignsWithCenteredNativeStyleText()
        {
            var parent = new Grid();
            parent.ColumnDefinitions.Add(new ColumnDefinition());
            parent.ColumnDefinitions.Add(new ColumnDefinition());
            var font = new FontFamily("Segoe UI");
            parent.Resources[VsFonts.EnvironmentFontFamilyKey] = font;
            parent.Resources[VsFonts.EnvironmentFontSizeKey] = 12.0;
            var control = new TextControl("Content type", "Markdown");
            var nativeText = new TextBlock { Text = "Ln: 622", FontFamily = font, FontSize = 12.0 };
            TextOptions.SetTextFormattingMode(nativeText, TextFormattingMode.Display);
            var nativeLabel = new Label { Content = nativeText, Padding = new Thickness(4, 2, 4, 2), VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(nativeLabel, 1);
            parent.Children.Add(control);
            parent.Children.Add(nativeLabel);
            parent.Measure(new Size(400, 24));
            parent.Arrange(new Rect(0, 0, 400, 24));

            var marginText = (TextBlock)control.Content;
            double marginTop = marginText.TransformToAncestor(parent).Transform(new Point()).Y;
            double nativeTop = nativeText.TransformToAncestor(parent).Transform(new Point()).Y;
            Assert.AreEqual(nativeTop, marginTop, 0.1);
        }

        [STATestMethod]
        public void CopyConfirmationPreservesLatestDiagnosticValueAndAccessibleName()
        {
            var control = new TextControl("Classification", "keyword");
            try
            {
                control.ShowCopyConfirmation();
                Assert.AreEqual("Copied", ((TextBlock)control.Content).Text);
                Assert.AreEqual("Editor diagnostics copied", AutomationProperties.GetName(control));
                Assert.AreEqual("keyword", control.Value);

                control.Value = "class name";
                Assert.AreEqual("Copied", ((TextBlock)control.Content).Text);
                control.ResetCopyConfirmation();

                Assert.AreEqual("class name", ((TextBlock)control.Content).Text);
                Assert.AreEqual("Classification: class name", AutomationProperties.GetName(control));
            }
            finally
            {
                control.ResetCopyConfirmation();
            }
        }

        [STATestMethod]
        public void RepeatedCopyAndCleanupLeaveTheControlReadyForNormalUpdates()
        {
            var control = new TextControl("Content type", "CSharp");
            try
            {
                control.ShowCopyConfirmation();
                control.ShowCopyConfirmation();
                control.ResetCopyConfirmation();
                control.ResetCopyConfirmation();
                control.Value = "Razor";

                Assert.AreEqual("Razor", ((TextBlock)control.Content).Text);
                Assert.AreEqual("Content type: Razor", AutomationProperties.GetName(control));
            }
            finally
            {
                control.ResetCopyConfirmation();
            }
        }
    }
}
