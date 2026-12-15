// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
using System;
using System.Globalization;
using System.IO;
using System.Windows.Data;
using System.Windows.Media.Imaging;

namespace VSCodex.Views;

/// <summary>Loads a small preview without keeping the attachment file open.</summary>
public sealed class AttachmentThumbnailConverter : IValueConverter
{
    /// <summary>Bounds the longest edge of the preview.</summary>
    private const int MaximumPreviewPixels = 192;

    /// <inheritdoc />
    public object? Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is not string path || string.IsNullOrWhiteSpace(path))
        {
            return null;
        }

        try
        {
            using var stream = File.OpenRead(path);
            var frame = BitmapFrame.Create(stream, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None);
            bool landscape = frame.PixelWidth >= frame.PixelHeight;
            int previewSize = Math.Min(Math.Max(frame.PixelWidth, frame.PixelHeight), MaximumPreviewPixels);
            stream.Position = 0;

            BitmapImage preview = new();
            preview.BeginInit();
            preview.CacheOption = BitmapCacheOption.OnLoad;
            preview.StreamSource = stream;
            if (landscape)
            {
                preview.DecodePixelWidth = previewSize;
            }
            else
            {
                preview.DecodePixelHeight = previewSize;
            }

            preview.EndInit();
            preview.Freeze();
            return preview;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or FormatException or NotSupportedException or ArgumentException)
        {
            return null;
        }
    }

    /// <inheritdoc />
    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => Binding.DoNothing;
}
