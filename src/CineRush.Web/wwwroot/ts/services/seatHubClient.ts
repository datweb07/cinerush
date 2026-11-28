import * as signalR from "@microsoft/signalr";
import type { SeatsUpdatedPayload } from "../types/seatMap";

export type ConnectionStateLabel = "connected" | "reconnecting" | "disconnected";

export class SeatHubClient {
  private readonly connection: signalR.HubConnection;
  private readonly showtimeId: string;

  constructor(
    showtimeId: string,
    onSeatsUpdated: (payload: SeatsUpdatedPayload) => void,
    onStateChanged: (state: ConnectionStateLabel) => void
  ) {
    this.showtimeId = showtimeId;
    this.connection = new signalR.HubConnectionBuilder()
      .withUrl("/hubs/seats")
      .withAutomaticReconnect([0, 1000, 3000, 5000, 10000])
      .configureLogging(signalR.LogLevel.Warning)
      .build();

    this.connection.on("SeatsUpdated", (payload: SeatsUpdatedPayload) => {
      onSeatsUpdated(payload);
    });

    this.connection.onreconnecting(() => onStateChanged("reconnecting"));
    this.connection.onreconnected(async () => {
      await this.joinShowtime();
      onStateChanged("connected");
    });
    this.connection.onclose(() => onStateChanged("disconnected"));
  }

  public async start(): Promise<void> {
    await this.connection.start();
    await this.joinShowtime();
  }

  public async stop(): Promise<void> {
    if (this.connection.state !== signalR.HubConnectionState.Disconnected) {
      try {
        await this.connection.invoke("LeaveShowtime", this.showtimeId);
      } catch {
        // Ignore errors when leaving during page unload
      }
      await this.connection.stop();
    }
  }

  private async joinShowtime(): Promise<void> {
    await this.connection.invoke("JoinShowtime", this.showtimeId);
  }
}
