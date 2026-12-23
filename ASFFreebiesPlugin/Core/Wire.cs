using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace ASFFreebiesPlugin.Core;

/// <summary>
///     Writes and reads the few protobuf fields the plugin needs itself. ASF's trimmed build only keeps the Steam messages
///     ASF uses, so the ones for library collections aren't there.
/// </summary>
internal static class Wire {
	private const int Varint = 0;
	private const int Fixed64 = 1;
	private const int Bytes = 2;
	internal const int Fixed32 = 5;

	internal readonly record struct Field(int Number, int Type, ulong Value, byte[]? Data) {
		internal string Text => Data != null ? Encoding.UTF8.GetString(Data) : "";
	}

	internal static void WriteNumber(Stream stream, int field, ulong value) {
		WriteVarint(stream, (ulong) ((field << 3) | Varint));
		WriteVarint(stream, value);
	}

	internal static void WriteFixed32(Stream stream, int field, uint value) {
		WriteVarint(stream, (ulong) ((field << 3) | Fixed32));
		WriteLittleEndian(stream, value, 4);
	}

	internal static void WriteFixed64(Stream stream, int field, ulong value) {
		WriteVarint(stream, (ulong) ((field << 3) | Fixed64));
		WriteLittleEndian(stream, value, 8);
	}

	internal static void WriteBytes(Stream stream, int field, byte[] data) {
		WriteVarint(stream, (ulong) ((field << 3) | Bytes));
		WriteVarint(stream, (ulong) data.Length);
		stream.Write(data, 0, data.Length);
	}

	/// <summary>Every field between two positions, in order. Throws <see cref="InvalidDataException" /> when it isn't valid.</summary>
	internal static List<Field> Read(byte[] data, int start, int end) {
		if ((start < 0) || (end > data.Length) || (start > end)) {
			throw new InvalidDataException("Steam's answer is cut short");
		}

		List<Field> result = [];
		int position = start;

		while (position < end) {
			ulong tag = ReadVarint(data, ref position, end);
			int number = (int) (tag >> 3);

			switch ((int) (tag & 7)) {
				case Varint:
					result.Add(new Field(number, Varint, ReadVarint(data, ref position, end), null));

					break;
				case Fixed64:
					result.Add(new Field(number, Fixed64, ReadFixed(data, ref position, end, 8), null));

					break;
				case Fixed32:
					result.Add(new Field(number, Fixed32, ReadFixed(data, ref position, end, 4), null));

					break;
				case Bytes:
					ulong length = ReadVarint(data, ref position, end);

					if (length > (ulong) (end - position)) {
						throw new InvalidDataException("Steam's answer is cut short");
					}

					byte[] content = new byte[(int) length];
					Array.Copy(data, position, content, 0, content.Length);
					position += content.Length;
					result.Add(new Field(number, Bytes, 0, content));

					break;
				default:
					throw new InvalidDataException("Steam's answer has an unknown field type");
			}
		}

		return result;
	}

	private static void WriteLittleEndian(Stream stream, ulong value, int size) {
		for (int i = 0; i < size; i++) {
			stream.WriteByte((byte) (value >> (8 * i)));
		}
	}

	private static void WriteVarint(Stream stream, ulong value) {
		while (value >= 0x80) {
			stream.WriteByte((byte) (value | 0x80));
			value >>= 7;
		}

		stream.WriteByte((byte) value);
	}

	private static ulong ReadVarint(byte[] data, ref int position, int end) {
		ulong value = 0;

		for (int shift = 0; shift < 64; shift += 7) {
			if (position >= end) {
				throw new InvalidDataException("Steam's answer is cut short");
			}

			byte part = data[position++];
			value |= (ulong) (part & 0x7F) << shift;

			if (part < 0x80) {
				return value;
			}
		}

		throw new InvalidDataException("Steam's answer has a number that is too long");
	}

	private static ulong ReadFixed(byte[] data, ref int position, int end, int size) {
		if (end - position < size) {
			throw new InvalidDataException("Steam's answer is cut short");
		}

		ulong value = 0;

		for (int i = 0; i < size; i++) {
			value |= (ulong) data[position++] << (8 * i);
		}

		return value;
	}
}
