using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using ASFFreebiesPlugin.Core;
using SteamKit2;
using SteamKit2.Internal;

namespace ASFFreebiesPlugin;

/// <summary>Calls Steam services over a bot's own connection with messages the plugin encodes itself (see <see cref="Wire" />).</summary>
internal sealed class SteamService : ClientMsgHandler {
	private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);

	private readonly ConcurrentDictionary<ulong, TaskCompletionSource<(EResult Result, byte[] Body)>> Waiting = new();

	/// <summary>Sends a request and waits for the answer. The result is <see cref="EResult.Timeout" /> when none comes.</summary>
	internal async Task<(EResult Result, byte[] Body)> Call(string method, byte[] body) {
		ulong job = Client.GetNextJobID();
		TaskCompletionSource<(EResult Result, byte[] Body)> answer = new(TaskCreationOptions.RunContinuationsAsynchronously);
		Waiting[job] = answer;

		try {
			Client.Send(new Request(method, body, job));

			// Task.WaitAsync is trimmed out of ASF's build
			Task first = await Task.WhenAny(answer.Task, Task.Delay(Timeout)).ConfigureAwait(false);

			return first == answer.Task ? await answer.Task.ConfigureAwait(false) : (EResult.Timeout, []);
		} finally {
			Waiting.TryRemove(job, out _);
		}
	}

	public override void HandleMsg(IPacketMsg packetMsg) {
		ArgumentNullException.ThrowIfNull(packetMsg);

		// Every message to the bot comes past here, so leave at once unless it answers one of ours
		if ((packetMsg.MsgType != EMsg.ServiceMethodResponse) || !Waiting.TryRemove(packetMsg.TargetJobID, out TaskCompletionSource<(EResult Result, byte[] Body)>? answer)) {
			return;
		}

		try {
			answer.TrySetResult(ReadAnswer(packetMsg.GetData()));
		} catch (Exception e) {
			answer.TrySetException(e);
		}
	}

	/// <summary>A packet is the message type (4 bytes), the header's length (4 bytes), the header and the body.</summary>
	internal static (EResult Result, byte[] Body) ReadAnswer(byte[] data) {
		if (data.Length < 8) {
			throw new InvalidDataException("Steam's answer is cut short");
		}

		int length = data[4] | (data[5] << 8) | (data[6] << 16) | (data[7] << 24);

		if ((length < 0) || (length > data.Length - 8)) {
			throw new InvalidDataException("Steam's answer is cut short");
		}

		EResult result = EResult.Fail;
		List<Wire.Field> header = Wire.Read(data, 8, 8 + length);

		// CMsgProtoBufHeader.eresult
		foreach (Wire.Field field in header.Where(static field => field.Number == 13)) {
			result = (EResult) (int) field.Value;
		}

		byte[] body = new byte[data.Length - 8 - length];
		Array.Copy(data, 8 + length, body, 0, body.Length);

		return (result, body);
	}

	/// <summary>A service request: CMsgProtoBufHeader with the method's name, then the encoded body.</summary>
	internal sealed class Request(string method, byte[] body, ulong job) : IClientMsg {
		private const uint ProtobufMask = 0x80000000;

		public bool IsProto => true;
		public EMsg MsgType => EMsg.ServiceMethodCallFromClient;
		public int SessionID { get; set; }
		public SteamID? SteamID { get; set; }

		public JobID TargetJobID { get; set; } = JobID.Invalid;
		public JobID SourceJobID { get; set; } = new(job);

		public byte[] Serialize() {
			using MemoryStream header = new();
			Wire.WriteFixed64(header, 1, SteamID?.ConvertToUInt64() ?? 0);
			Wire.WriteNumber(header, 2, (ulong) SessionID);
			Wire.WriteFixed64(header, 10, job);
			Wire.WriteBytes(header, 12, Encoding.UTF8.GetBytes(method));
			byte[] headerBytes = header.ToArray();

			using MemoryStream packet = new();
			WriteUInt32(packet, (uint) MsgType | ProtobufMask);
			WriteUInt32(packet, (uint) headerBytes.Length);
			packet.Write(headerBytes, 0, headerBytes.Length);
			packet.Write(body, 0, body.Length);

			return packet.ToArray();
		}

		public void Deserialize(byte[] data) => throw new NotSupportedException();

		private static void WriteUInt32(MemoryStream stream, uint value) {
			for (int i = 0; i < 4; i++) {
				stream.WriteByte((byte) (value >> (8 * i)));
			}
		}
	}
}
