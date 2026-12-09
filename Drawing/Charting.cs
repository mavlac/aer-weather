using Aer.Data;
using Aer.Utils;
using Aer.Utils.Extensions;
using Aer.Weather;
using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.Brushes;
using Microsoft.Graphics.Canvas.Geometry;
using Microsoft.Graphics.Canvas.Text;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using Windows.Foundation;
using Windows.UI;

namespace Aer.Drawing
{
	public static class Charting
	{
		public enum DataMode { Normal, Apparent }

		public static void DrawChart(CanvasDrawingSession ds, Size size, List<HourlyForecast> hourly, DataMode dataMode, Theme theme, bool transparentBackground)
		{
			// Set True to draw visual helpers for debugging chart layout
			bool visualDebug = false;

			// Responsivity
			float width = (float)size.Width;
			float height = (float)size.Height;
			const float defaultWidth = 600;
			bool isWide = width > defaultWidth;

			// Helper for working with coordinates with left-bottom 0,0 origin.
			// Running coordinates through this draws them onto canvas that has origin in left-top, which is pain to draw charts in.
			var chart = new ChartSpace(height);

			// Trim data
			const int defaultHours = 61;
			int extraHours = isWide ? (int)((width - defaultWidth) / 10f) : 0; // Each 20 points of width is an extra hour to show
			hourly = hourly.Take(defaultHours + extraHours).ToList();

			// Colors
			Color pageBackgroungColor; // Page background, when opaque and for text outlines
			Color mainColor; // Temp line and labels
			Color fillColor; // Spline to bottom fill
			Color freezeFillColor;
			Color gridColor, legendColor, rainBarColor, snowBarColor;
			Color rainBarMutedColor, snowBarMutedColor; // Suppressed rain/snow bars when showing apparent
			switch (theme)
			{
				case Theme.Light:
					pageBackgroungColor = Color.FromArgb(255, 249, 249, 249);
					mainColor = Color.FromArgb(255, 26, 26, 26);
					fillColor = Color.FromArgb(255, 243, 243, 243);
					freezeFillColor = Color.FromArgb(48, 135, 206, 250);
					gridColor = Colors.Gainsboro;
					legendColor = Colors.Gray;
					rainBarColor = Colors.LightSkyBlue; // #84C9F3
					snowBarColor = Colors.White;
					rainBarMutedColor = Color.FromArgb(255, 205, 233, 250);
					snowBarMutedColor = snowBarColor;
					break;
				
				default:
					pageBackgroungColor = Color.FromArgb(255, 39, 39, 39);
					mainColor = Colors.White;
					fillColor = Color.FromArgb(255, 32, 32, 32);
					freezeFillColor = Color.FromArgb(32, 173, 216, 230);
					gridColor = Color.FromArgb(255, 65, 65, 65);
					legendColor = Colors.Gray;
					rainBarColor = Color.FromArgb(255, 19, 130, 197);
					snowBarColor = Colors.White;
					rainBarMutedColor = Color.FromArgb(255, 30, 70, 92);
					snowBarMutedColor = Color.FromArgb(255, 92, 92, 92);
					break;
			}

			// Visual preferences
			float mainLineStrokeWidth = Preferences.UseThickChartLine ? 1.7f : 1f;
			const float gridStrokeWidth = 1f;
			const float rainSnowBarCornerRadius = 1.5f;
			const float rainSnowBarGutter = 1f;
			const float snowBarHeightMultiplier = 0.2f;
			const float rainBarHeightMultiplier = 0.2f;
			const float snowBarDotRadius = 1.667f;

			// Fonts
			var textFormat = new CanvasTextFormat
			{
				FontFamily = "Segoe UI",
				FontSize = 12
			};
			var textFormatCentered = new CanvasTextFormat
			{
				FontFamily = "Segoe UI",
				FontSize = 12,
				HorizontalAlignment = CanvasHorizontalAlignment.Center,
				VerticalAlignment = CanvasVerticalAlignment.Center
			};
			var weatherFont = (FontFamily)Application.Current.Resources["WeatherIconsFont"];
			var iconFormat = new CanvasTextFormat
			{
				FontFamily = weatherFont.Source,
				FontSize = 13,
				HorizontalAlignment = CanvasHorizontalAlignment.Center,
				VerticalAlignment = CanvasVerticalAlignment.Center
			};

			// Culture
			var culture = CultureInfo.InvariantCulture;

			// Horizontal scaling
			float hourWidth = width / (hourly.Count - 1);

			// Vertical scaling
			// Paddings are to limit the chart spline within
			float paddingBottom = Math.Max(100f, height * 0.33f);
			float paddingTop = Math.Max(35f, (height - paddingBottom) * 0.22f);
			// Find min/max temperatures
			float minTemp = float.PositiveInfinity;
			float maxTemp = float.NegativeInfinity;
			foreach (var hourlyForecast in hourly)
			{
				minTemp = Math.Min(minTemp, (float)hourlyForecast.Temperature);
				maxTemp = Math.Max(maxTemp, (float)hourlyForecast.Temperature);
			}
			// Total temperature range, used to calculate how tall one degree is in pixels
			float tempRange = maxTemp - minTemp;
			if (tempRange < 0.1f) tempRange = 0.1f; // avoid division by zero
			if (tempRange < 5f) tempRange = 5f; // avoid too small range, which would make the spline jump up and down too dramatically for small temperature changes
			// How tall one degree is in pixels
			float degreeHeight = (height - (paddingTop + paddingBottom)) / tempRange;
			// Actual position of 0 °C based on data range
			float dataZeroY = (0 - minTemp) * degreeHeight + paddingBottom;
			float zeroDegPositionY = dataZeroY;

			// Main temperature line points data
			var temperatureLinePoints = hourly.Select((h, i) =>
			{
				float x = hourWidth * i;
				float y = zeroDegPositionY + (float)h.Temperature * degreeHeight;
				return new Vector2(x, y);
			}).ToList();
			// Apparent temperature line points data
			var apparentTemperatureLinePoints = hourly.Select((h, i) =>
			{
				float x = hourWidth * i;
				float y = zeroDegPositionY + (float)h.ApparentTemperature * degreeHeight;
				return new Vector2(x, y);
			}).ToList();


			// Drawing
			ds.Antialiasing = CanvasAntialiasing.Antialiased;
			ds.TextAntialiasing = CanvasTextAntialiasing.Auto;

			// Background - opacity is optional and not used in app window
			ds.Clear(transparentBackground ? Colors.Transparent : pageBackgroungColor);

			// Main temperature fill
			var fillBrush = new CanvasSolidColorBrush(ds, fillColor);
			DrawMainTemperatureSpline(ds, temperatureLinePoints, chart, null, 0f, fillBrush);

			// Sub-zero fill
			var freezeFillBrush = new CanvasLinearGradientBrush(ds, freezeFillColor, freezeFillColor.WithAlpha(0))
			{
				StartPoint = new Vector2(0, chart.Y(zeroDegPositionY)), // Gradient brush construction
				EndPoint = new Vector2(0, chart.Y(30f))
			};
			int startSubZeroIndex = -1;
			for (int i = 0; i < hourly.Count; i++)
			{
				bool isLastGraphHour = i == hourly.Count - 1;

				if (startSubZeroIndex == -1 && hourly[i].Temperature < 0)
				{
					startSubZeroIndex = Math.Clamp(i - 1, 0, i); // Start from the previous hour
				}
				else if (startSubZeroIndex != -1 && (hourly[i].Temperature >= 0 || isLastGraphHour))
				{
					// A range to fill
					var subZeroPoints = hourly.Skip(startSubZeroIndex).Take(i - startSubZeroIndex + 1).Select((h, idx) =>
					{
						bool leftEdge = idx is 0;
						bool rightEdge = idx == (i - startSubZeroIndex);
						float x = hourWidth * (startSubZeroIndex + idx);
						if (leftEdge) x += rainSnowBarGutter;
						float y = zeroDegPositionY + (float)h.Temperature * degreeHeight;
						return new Vector2(x, y);
					}).ToList();
					DrawMainTemperatureSpline(ds, subZeroPoints, chart, null, 0f, freezeFillBrush);
					startSubZeroIndex = -1; // Reset
				}
			}

			// Zero degree horizontal line
			// Draw only if not above top padding (a little upper) and under some constant height
			if (zeroDegPositionY > (paddingBottom - 15f) && zeroDegPositionY < (height - 30f))
			{
				var strokeStyle = new CanvasStrokeStyle();
				float strokeWidth = mainLineStrokeWidth;
				strokeStyle.StartCap = strokeStyle.EndCap = CanvasCapStyle.Round;
				strokeStyle.DashStyle = CanvasDashStyle.Dash;
				strokeStyle.DashOffset = hourWidth / strokeWidth * 0.5f;
				float dotLength = 0.175f;
				strokeStyle.CustomDashStyle = [dotLength / strokeWidth, (hourWidth - dotLength) / strokeWidth];
				ds.DrawLine(0f, chart.Y(zeroDegPositionY), width, chart.Y(zeroDegPositionY), gridColor, strokeWidth, strokeStyle);
			}

			// Legend - Grid
			var labels = new List<(string label, float x, float y)>();
			for (int i = 0; i < hourly.Count; i++)
			{
				int hour = hourly[i].LocalTime.Hour;
				bool isNewDayMarker = hour is 0;
				bool isTimeMarker = isWide ? hour is 6 or 12 or 18 : hour is 12;
				float x = hourWidth * i;
				float y = isNewDayMarker ? zeroDegPositionY + (float)hourly[i].Temperature * degreeHeight : 25;
				if (isNewDayMarker || isTimeMarker)
				{
					bool isLineOnEdge = x < 10 || x > width - 10; // Skip vertical lines that would be on edge of chart, looks bad
					if (!isLineOnEdge)
						ds.DrawLine(x, chart.Y(y), x, chart.Y(0), gridColor, gridStrokeWidth);

					string label =
						isNewDayMarker
						? culture.DateTimeFormat.GetAbbreviatedDayName(hourly[i].LocalTime.DayOfWeek).ToUpper()
						: hour.ToString();

					bool isLabelOnRightEdge = x > width - 35; // Skip label shortly overlapping right edge
					if (!isLabelOnRightEdge)
						labels.Add((label, x + 8, chart.Y(0 + 22)));
				}
			}
			// Legend - Condition icons
			Color legendDrawColor = (dataMode is DataMode.Apparent) ? gridColor : legendColor; // Suppressed on "feels like"
			int eachNthHour = isWide ? 3 : 6; // Density
			int startHourlyIndex = 0;
			// When dense, got to start at hours 0,3,6,9,12.. When sparse, got to start at hours 0,6,12,18..
			// Find the start from where to draw first icon
			while (hourly[startHourlyIndex].LocalTime.Hour % eachNthHour != 0) // Look for the first divisible
			{
				startHourlyIndex++;
			}
			for (int i = startHourlyIndex; i < hourly.Count; i += eachNthHour)
			{
				float x = hourWidth * i;
				bool isOnRightEdge = x > width - 35;
				if (!isOnRightEdge)
				{
					var glyph = WeatherIconsUtils.GetWeatherIcon(hourly[i].WeatherCode, hourly[i].IsDaytime);
					ds.DrawText(glyph, x + 15f, chart.Y(40f), legendDrawColor, iconFormat);
				}
			}
			// Legend - Labels
			foreach (var (label, x, y) in labels)
			{
				ds.DrawText(label, x, y, legendDrawColor, textFormat);
			}

			// Rain and snow bars
			// When apparent temperature spline is shown, use muted variants
			Color rainBarDrawColor = (dataMode is DataMode.Apparent) ? rainBarMutedColor : rainBarColor;
			Color snowBarDrawColor = (dataMode is DataMode.Apparent) ? snowBarMutedColor : snowBarColor;
			const float barBottom = 60f;
			const float minBarHeight = 0.15f;
			float maxBarHeight = height - barBottom - 1;
			if (visualDebug)
			{
				ds.DrawLine(0f, chart.Y(barBottom), width, chart.Y(barBottom), Colors.Blue, 0.5f);
				ds.DrawLine(0f, chart.Y(barBottom + maxBarHeight), width, chart.Y(barBottom + maxBarHeight), Colors.Blue, 0.5f);
			}
			for (int i = 0; i < hourly.Count; i++)
			{
				float rain = (float)hourly[i].Rain;
				float rainRounded = (float)Math.Round(rain, 1);
				float snow = (float)hourly[i].Snowfall;
				float snowRounded = (float)Math.Round(snow, 1);
				bool drawRainBar = rain > float.Epsilon;
				bool drawSnowBar = snow > float.Epsilon;
				float x = hourWidth * i + rainSnowBarGutter;
				float barWidth = hourWidth - rainSnowBarGutter;
				float rainBarHeight = (rainRounded + minBarHeight) * (height * rainBarHeightMultiplier);
				rainBarHeight = MathF.Min(rainBarHeight, maxBarHeight);
				float snowBarHeight = (snowRounded + minBarHeight) * (height * snowBarHeightMultiplier);
				snowBarHeight = MathF.Min(snowBarHeight, maxBarHeight);
				bool drawSnowBarDot = (theme is Theme.Light) && drawSnowBar;
				if (drawRainBar && !drawSnowBar)
				{
					ds.FillRoundedRectangle(x, chart.Y(barBottom), barWidth, -rainBarHeight, rainSnowBarCornerRadius, rainSnowBarCornerRadius, rainBarDrawColor);
				}
				else if (drawSnowBar && !drawRainBar)
				{
					ds.FillRoundedRectangle(x, chart.Y(barBottom), barWidth, -snowBarHeight, rainSnowBarCornerRadius, rainSnowBarCornerRadius, snowBarDrawColor);
				}
				else if (drawRainBar && drawSnowBar)
				{
					// The smaller value bar on top of the higher value one
					(float height, Color color) backBar = rain > snow ? (rainBarHeight, rainBarDrawColor) : (snowBarHeight, snowBarDrawColor);
					(float height, Color color) frontBar = rain > snow ? (snowBarHeight, snowBarDrawColor) : (rainBarHeight, rainBarDrawColor);
					// Higher back one
					ds.FillRoundedRectangle(x, chart.Y(barBottom), barWidth, -backBar.height, rainSnowBarCornerRadius, rainSnowBarCornerRadius, backBar.color);
					// And the smaller front one is striped
					DrawStripedBar(ds, x, chart.Y(barBottom), barWidth, -frontBar.height, rainSnowBarCornerRadius, rainBarDrawColor, snowBarDrawColor);

					// Snow bar dot only if both bar overlaying and snow is back and significantly higher than rain
					drawSnowBarDot = drawSnowBarDot && snowBarHeight > rainBarHeight + 4;
				}

				if (drawSnowBarDot)
				{
					// Light theme snow bars needs to have a dot in order to be visible
					float lineCapY = barBottom + snowBarHeight;
					ds.FillCircle(x + barWidth / 2f, chart.Y(lineCapY), snowBarDotRadius, rainBarDrawColor);
				}
			}

			// Temperature spline
			if (dataMode is DataMode.Normal)
			{
				DrawMainTemperatureSpline(ds, temperatureLinePoints, chart, mainColor, mainLineStrokeWidth, null);
			}
			else
			{
				DrawMainTemperatureSpline(ds, apparentTemperatureLinePoints, chart, mainColor, mainLineStrokeWidth, null);
			}

			// Temperature readings
			var dayExtremes = new List<DayExtremes>();
			var currentExtremes = new DayExtremes();
			// Daily extremes
			int lastDay = hourly[0].LocalTime.Day;
			for (int i = 0; i < hourly.Count; i++)
			{
				if (hourly[i].LocalTime.Day != lastDay)
				{
					dayExtremes.Add(currentExtremes);
					currentExtremes = new DayExtremes();
					lastDay = hourly[i].LocalTime.Day;
				}
				
				double temperature = (dataMode is DataMode.Apparent) ? hourly[i].ApparentTemperature : hourly[i].Temperature;
				int dayHour = hourly[i].LocalTime.Hour;
				if (temperature < currentExtremes.DayLow.temperature)
					currentExtremes.DayLow = (temperature, i, dayHour);
				if (temperature > currentExtremes.DayHigh.temperature)
					currentExtremes.DayHigh = (temperature, i, dayHour);
			}
			dayExtremes.Add(currentExtremes);

			// Day Low/High labels
			DayExtremes? previousPrintedLow = null;
			DayExtremes? previousPrintedHigh = null;
			for (int i = 0; i < dayExtremes.Count; i++)
			{
				var day = dayExtremes[i];
				var nextDay = (i < dayExtremes.Count - 1) ? dayExtremes[i + 1] : null;
				float x, y;
				string label;
				bool isOnLeftEdge, isOnRightEdge, isVerticallyOut, isNextToPrevious;
				bool printLow, printHigh;

				// Vertical limits
				float maxTopEdge = height - paddingTop / 2f;
				// Bottom edge can overlap supressed legend, when showing apparent temperature
				float minBottomEdge = (dataMode is DataMode.Apparent) ? 20f : paddingBottom / 2f;

				// Low
				x = hourWidth * day.DayLow.chartHour;
				y = zeroDegPositionY + (float)day.DayLow.temperature * degreeHeight;
				label = ((int)Math.Round(TemperatureUtils.GetTemperatureInPreferredUnit(day.DayLow.temperature))).ToString();
				isOnLeftEdge = x < 10;
				isOnRightEdge = x > width - 15;
				isVerticallyOut = y > maxTopEdge || y < minBottomEdge;
				isNextToPrevious =
					previousPrintedLow != null && day.DayLow.chartHour - previousPrintedLow.DayLow.chartHour <= 3 ||
					previousPrintedHigh != null && day.DayLow.chartHour - previousPrintedHigh.DayHigh.chartHour <= 3;
				// This is a hacky way to avoid printing a low label on the last hour of a day when the next day has an even lower temperature (and will most likely print a low label after a day start)
				bool isLastHourOfDay = day.DayLow.dayHour == 23;
				bool isLastHourAndNextDayTemperatureDescendsEvenMore = isLastHourOfDay && nextDay != null && nextDay.DayLow.temperature < day.DayLow.temperature;
				printLow = !isOnRightEdge && !isOnLeftEdge && !isVerticallyOut && !isNextToPrevious && !isLastHourOfDay;
				if (printLow)
					DrawTextWithOutline(ds, label, x, chart.Y(y - 12), mainColor, pageBackgroungColor, textFormatCentered);
				
				// High
				x = hourWidth * day.DayHigh.chartHour;
				y = zeroDegPositionY + (float)day.DayHigh.temperature * degreeHeight;
				label = ((int)Math.Round(TemperatureUtils.GetTemperatureInPreferredUnit(day.DayHigh.temperature))).ToString();
				isOnLeftEdge = x < 10;
				isOnRightEdge = x > width - 15;
				isVerticallyOut = y > maxTopEdge || y < minBottomEdge;
				isNextToPrevious =
					previousPrintedHigh != null && day.DayHigh.chartHour - previousPrintedHigh.DayHigh.chartHour <= 3 ||
					previousPrintedLow != null && day.DayHigh.chartHour - previousPrintedLow.DayLow.chartHour <= 3;
				printHigh = !isOnRightEdge && !isOnLeftEdge && !isVerticallyOut && !isNextToPrevious;
				if (printHigh)
					DrawTextWithOutline(ds, label, x, chart.Y(y + 12), mainColor, pageBackgroungColor, textFormatCentered);
				
				if (printLow)
					previousPrintedLow = day;
				if (printHigh)
					previousPrintedHigh = day;
			}

			// Helpers drawn above
			if (visualDebug)
			{
				ds.DrawLine(0f, chart.Y(paddingBottom), width, chart.Y(paddingBottom), Colors.Orange, 0.5f);
				ds.DrawLine(0f, chart.Y(height - paddingTop), width, chart.Y(height - paddingTop), Colors.Orange, 0.5f);
			}
		}

		private class ChartSpace(float height)
		{
			private readonly float _height = height;
			
			public float Height => _height;
			public float Y(float y) => _height - y;
			public Vector2 XY(float x, float y) => new(x, _height - y);
			public Vector2 XY(Vector2 v) => new(v.X, _height - v.Y);
		}

		/// <summary>
		/// Draws a smooth curve through the given points using quadratic Beziers.
		/// Points should be in “data coordinates” (before flipping Y).
		/// </summary>
		private static void DrawMainTemperatureSpline(CanvasDrawingSession ds, List<Vector2> points, ChartSpace chart, Color? lineColor, float lineThickness, ICanvasBrush? fillBrush)
		{
			if (points.Count < 2)
				return;

			// Fill
			if (fillBrush is not null)
			{
				var fillArea = BuildSpline(ds, points, chart);
				
				// Extend to bottom corners
				fillArea.AddLine(new Vector2(chart.XY(points[^1]).X, chart.Y(0)));
				fillArea.AddLine(new Vector2(chart.XY(points[0]).X, chart.Y(0)));
				fillArea.EndFigure(CanvasFigureLoop.Closed);
				
				ds.FillGeometry(CanvasGeometry.CreatePath(fillArea), fillBrush);
			}

			// Spline
			if (lineColor.HasValue)
			{
				var spline = BuildSpline(ds, points, chart);
				
				spline.EndFigure(CanvasFigureLoop.Open);
				var strokeStyle = new CanvasStrokeStyle();
				strokeStyle.StartCap = strokeStyle.EndCap = CanvasCapStyle.Round;
				
				ds.DrawGeometry(CanvasGeometry.CreatePath(spline), lineColor.Value, lineThickness, strokeStyle);
			}



			static CanvasPathBuilder BuildSpline(CanvasDrawingSession ds, List<Vector2> points, ChartSpace chart)
			{
				var builder = new CanvasPathBuilder(ds);
				builder.BeginFigure(chart.XY(points[0]));

				for (int i = 0; i < points.Count - 1; i++)
				{
					var p0 = chart.XY(points[i]);
					var p1 = chart.XY(points[i + 1]);
					var mid = (p0 + p1) / 2;
					builder.AddQuadraticBezier(p0, mid);
				}

				builder.AddLine(chart.XY(points[^1]));
				return builder;
			}
		}

		private static void DrawStripedBar(CanvasDrawingSession ds, float x, float y, float width, float height, float cornerRadius, Color color1, Color color2)
		{
			// Create a small off-screen pattern (tile)
			int patternSize = 4;
			var pattern = new CanvasRenderTarget(ds, patternSize, patternSize, 96);
			using (var patternDs = pattern.CreateDrawingSession())
			{
				// Fill background color
				patternDs.Clear(color1);
				// Draw a stripe
				patternDs.FillRectangle(0, 0, patternSize, patternSize / 2f, color2);
			}

			// Create an image brush using that pattern
			var brush = new CanvasImageBrush(ds, pattern);
			brush.ExtendX = CanvasEdgeBehavior.Wrap;
			brush.ExtendY = CanvasEdgeBehavior.Wrap;
			brush.Interpolation = CanvasImageInterpolation.Linear;
			brush.Transform = Matrix3x2.CreateRotation((float)(-Math.PI / 4.5f));

			// Fill the bar area
			ds.FillRoundedRectangle(x, y, width, height, cornerRadius, cornerRadius, brush);
		}

		private static void DrawTextWithOutline(
			CanvasDrawingSession ds,
			string text,
			float x,
			float y,
			Color color,
			Color outlineColor,
			CanvasTextFormat textFormat)
		{
			for (int ox = -1; ox <= 1; ox++)
			{
				for (int oy = -1; oy <= 1; oy++)
				{
					if (ox != 0 || oy != 0)
						ds.DrawText(text, x + ox, y + oy, outlineColor, textFormat);
				}
			}

			ds.DrawText(text, x, y, color, textFormat);
		}

		/// <summary>
		/// Stores a minimal and maximum temperature, with a corresponding chart hour of a day.
		/// Used for drawing daily low/high labels on the chart.
		/// </summary>
		private record DayExtremes
		{
			public (double temperature, int chartHour, int dayHour) DayLow = (double.PositiveInfinity, -1, -1);
			public (double temperature, int chartHour, int dayHour) DayHigh = (double.NegativeInfinity, -1, -1);
		}
	}
}
