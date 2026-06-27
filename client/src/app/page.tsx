"use client";

import React, { useState, useEffect, useRef } from "react";
import * as signalR from "@microsoft/signalr";

const pieceSymbols: Record<string, string> = {
  King: "♚",
  Queen: "♛",
  Rook: "♜",
  Bishop: "♝",
  Knight: "♞",
  Pawn: "♟",
};

export default function Home() {
  const [username, setUsername] = useState<string>(
    "Player" + Math.floor(Math.random() * 1000),
  );
  const [isConnected, setIsConnected] = useState<boolean>(false);
  const [queueJoined, setQueueJoined] = useState<boolean>(false);
  const [roomId, setRoomId] = useState<string | null>(null);

  const [whiteTimeMs, setWhiteTimeMs] = useState<number>(600000);
  const [blackTimeMs, setBlackTimeMs] = useState<number>(600000);

  const [gameState, setGameState] = useState<any>(null);
  const [latency, setLatency] = useState<number | null>(null);
  const [selectedSquare, setSelectedSquare] = useState<string | null>(null);
  const [error, setError] = useState<string | null>(null);

  const connectionRef = useRef<signalR.HubConnection | null>(null);
  const latencyIntervalRef = useRef<NodeJS.Timeout | null>(null);

  useEffect(() => {
    return () => {
      stopLatencyPinger();
      if (connectionRef.current) {
        connectionRef.current.stop();
      }
    };
  }, []);

  useEffect(() => {
    if (!gameState || gameState.isFinished || !isConnected) return;

    const interval = setInterval(() => {
      if (gameState.activeColor === "White") {
        setWhiteTimeMs((prev) => Math.max(0, prev - 100));
      } else {
        setBlackTimeMs((prev) => Math.max(0, prev - 100));
      }
    }, 100);

    return () => clearInterval(interval);
  }, [gameState, isConnected]);

  const startLatencyPinger = (activeRoomId: string) => {
    stopLatencyPinger();
    latencyIntervalRef.current = setInterval(async () => {
      const conn = connectionRef.current;
      if (conn && conn.state === signalR.HubConnectionState.Connected) {
        try {
          const start = performance.now();
          await conn.invoke("Ping");
          const end = performance.now();
          const rtt = Math.round(end - start);
          setLatency(rtt);
          await conn.invoke("SubmitLatency", activeRoomId, rtt);
        } catch (err) {
          console.error("Failed to ping latency: ", err);
        }
      }
    }, 5000);
  };

  const stopLatencyPinger = () => {
    if (latencyIntervalRef.current) {
      clearInterval(latencyIntervalRef.current);
      latencyIntervalRef.current = null;
    }
  };

  const connect = async () => {
    if (!username.trim()) {
      setError("Username cannot be empty.");
      return;
    }

    setError(null);

    const conn = new signalR.HubConnectionBuilder()
      .withUrl(
        `http://localhost:8080/hubs/game?username=${encodeURIComponent(username)}`,
      )
      .withAutomaticReconnect()
      .build();

    conn.on("QueueJoined", (ticket: any) => {
      setQueueJoined(true);
      setError(null);
    });

    conn.on("QueueLeft", (user: string) => {
      setQueueJoined(false);
    });

    conn.on("MatchFound", async (foundRoomId: string) => {
      setRoomId(foundRoomId);
      setQueueJoined(false);
      try {
        await conn.invoke("JoinRoom", foundRoomId);
        startLatencyPinger(foundRoomId);
      } catch (err: any) {
        setError("Failed to join matched room: " + err.message);
      }
    });

    conn.on("GameStateUpdate", (state: any) => {
      setGameState(state);
      setRoomId(state.roomId);
      setWhiteTimeMs(state.whiteTimeMs);
      setBlackTimeMs(state.blackTimeMs);
      setSelectedSquare(null);
      setError(null);
    });

    conn.on("GameEnded", (result: any) => {
      setGameState((prev: any) => {
        if (!prev) return null;
        return {
          ...prev,
          isFinished: true,
          winner: result.winner,
          terminationReason: result.terminationReason,
        };
      });
      stopLatencyPinger();
    });

    conn.on("Error", (message: string) => {
      setError(message);
    });

    try {
      await conn.start();
      connectionRef.current = conn;
      setIsConnected(true);
    } catch (err: any) {
      setError("Connection failed: " + err.message);
    }
  };

  const disconnect = async () => {
    stopLatencyPinger();
    if (connectionRef.current) {
      await connectionRef.current.stop();
      connectionRef.current = null;
    }
    setIsConnected(false);
    setQueueJoined(false);
    setRoomId(null);
    setGameState(null);
    setLatency(null);
    setSelectedSquare(null);
    setError(null);
  };

  const joinQueue = async () => {
    if (connectionRef.current) {
      try {
        await connectionRef.current.invoke("JoinQueue", username);
      } catch (err: any) {
        setError("Failed to join queue: " + err.message);
      }
    }
  };

  const leaveQueue = async () => {
    if (connectionRef.current) {
      try {
        await connectionRef.current.invoke("LeaveQueue", username);
      } catch (err: any) {
        setError("Failed to leave queue: " + err.message);
      }
    }
  };

  const handleSquareClick = async (square: string) => {
    if (!gameState || gameState.isFinished) return;

    if (selectedSquare === square) {
      setSelectedSquare(null);
      return;
    }

    if (selectedSquare === null) {
      const piece = gameState.board[square];
      if (piece) {
        setSelectedSquare(square);
      }
    } else {
      if (connectionRef.current && roomId) {
        try {
          // Pawn Promotion simplified: auto-promotes to Queen
          const piece = gameState.board[selectedSquare];
          const isPawn = piece?.type === "Pawn";
          const isPromoRank =
            (piece?.color === "White" && square[1] === "8") ||
            (piece?.color === "Black" && square[1] === "1");
          const promoPiece = isPawn && isPromoRank ? "Queen" : null;

          let targetSquare = square;

          if (piece?.type === "King") {
            const targetPiece = gameState.board[square];
            if (targetPiece?.type === "Rook" && targetPiece?.color === piece.color) {
              const row = piece.color === "White" ? "1" : "8";
              if (square[0] === "a") {
                targetSquare = `c${row}`;
              } else if (square[0] === "h") {
                targetSquare = `g${row}`;
              }
            } else if (square === "b1" && piece.color === "White") {
              targetSquare = "c1";
            } else if (square === "b8" && piece.color === "Black") {
              targetSquare = "c8";
            }
          }

          await connectionRef.current.invoke(
            "MakeMove",
            roomId,
            selectedSquare,
            targetSquare,
            promoPiece,
          );
          setSelectedSquare(null);
          setError(null);
        } catch (err: any) {
          setError(err.message);
          setSelectedSquare(null);
        }
      }
    }
  };

  const resign = async () => {
    if (connectionRef.current && roomId) {
      try {
        await connectionRef.current.invoke("Resign", roomId);
      } catch (err: any) {
        setError("Failed to resign: " + err.message);
      }
    }
  };

  const formatTime = (ms: number) => {
    const totalSecs = Math.max(0, Math.floor(ms / 1000));
    const mins = Math.floor(totalSecs / 60);
    const secs = totalSecs % 60;
    return `${mins}:${secs.toString().padStart(2, "0")}`;
  };

  const playerColor = gameState && username === gameState.whitePlayer
    ? "White"
    : gameState && username === gameState.blackPlayer
      ? "Black"
      : null;

  const isFlipped = playerColor === "Black";

  const boardGrid = [];
  if (isFlipped) {
    for (let r = 0; r < 8; r++) {
      for (let c = 7; c >= 0; c--) {
        const colChar = String.fromCharCode(97 + c);
        const rowNum = r + 1;
        boardGrid.push(`${colChar}${rowNum}`);
      }
    }
  } else {
    for (let r = 7; r >= 0; r--) {
      for (let c = 0; c < 8; c++) {
        const colChar = String.fromCharCode(97 + c);
        const rowNum = r + 1;
        boardGrid.push(`${colChar}${rowNum}`);
      }
    }
  }

  return (
    <div className="flex flex-col min-h-screen bg-gray-900 text-white font-sans items-center py-8 px-4">
      <div className="w-full max-w-xl flex flex-col gap-6">
        <div className="bg-gray-800 rounded-lg p-4 shadow-md border border-gray-700">
          <h2 className="text-lg font-semibold mb-3 border-b border-gray-700 pb-1 text-gray-300">
            Connection & Matchmaking
          </h2>

          <div className="flex flex-col gap-3">
            <div className="flex gap-2">
              <input
                type="text"
                disabled={isConnected}
                value={username}
                onChange={(e) => setUsername(e.target.value)}
                placeholder="Enter Username"
                className="flex-1 px-3 py-2 bg-gray-950 rounded border border-gray-700 text-white disabled:opacity-50 focus:outline-none focus:ring-1 focus:ring-blue-500"
              />
              {!isConnected ? (
                <button
                  onClick={connect}
                  className="px-4 py-2 bg-blue-600 hover:bg-blue-700 rounded font-medium transition-colors"
                >
                  Connect
                </button>
              ) : (
                <button
                  onClick={disconnect}
                  className="px-4 py-2 bg-rose-600 hover:bg-rose-700 rounded font-medium transition-colors"
                >
                  Disconnect
                </button>
              )}
            </div>

            <div className="flex flex-wrap items-center gap-4 text-sm mt-1 text-gray-300">
              <div className="flex items-center gap-2">
                <span>Status:</span>
                {!isConnected ? (
                  <span className="text-rose-400 font-bold">Disconnected</span>
                ) : queueJoined ? (
                  <span className="text-amber-400 font-bold">
                    In Matchmaking Queue
                  </span>
                ) : roomId ? (
                  <span className="text-green-400 font-bold">
                    In Active Game
                  </span>
                ) : (
                  <span className="text-blue-400 font-bold">
                    Connected & Idle
                  </span>
                )}
              </div>

              {isConnected && !roomId && (
                <div className="flex gap-2">
                  {!queueJoined ? (
                    <button
                      onClick={joinQueue}
                      className="px-3 py-1 bg-amber-500 hover:bg-amber-600 text-gray-950 font-bold rounded text-xs transition-colors"
                    >
                      Enter Queue
                    </button>
                  ) : (
                    <button
                      onClick={leaveQueue}
                      className="px-3 py-1 bg-rose-500 hover:bg-rose-600 text-white font-bold rounded text-xs transition-colors"
                    >
                      Leave Queue
                    </button>
                  )}
                </div>
              )}
            </div>
          </div>
        </div>

        {error && (
          <div className="bg-rose-900 border border-rose-700 text-rose-200 px-4 py-3 rounded relative text-sm">
            <strong className="font-bold">Error: </strong>
            <span>{error}</span>
          </div>
        )}

        {gameState && (
          <div className="flex flex-col gap-4">
            <div className="flex justify-between items-center bg-gray-800 p-3 rounded-lg border border-gray-700 text-sm">
              <div className="flex flex-col items-start">
                <span className="text-gray-400 text-xs font-semibold">
                  WHITE ({gameState.whitePlayer})
                </span>
                <span
                  className={`text-xl font-bold font-mono mt-0.5 ${gameState.activeColor === "White" ? "text-blue-400" : "text-white"}`}
                >
                  {formatTime(whiteTimeMs)}
                </span>
              </div>

              <div className="flex flex-col items-center gap-0.5">
                <span className="text-xs px-2 py-0.5 rounded bg-gray-900 text-gray-400">
                  Room:{" "}
                  <span className="font-mono text-blue-400">{roomId}</span>
                </span>
                {latency !== null && (
                  <span
                    className={`text-xs font-semibold ${latency > 200 ? "text-rose-400" : "text-green-400"}`}
                  >
                    Ping: {latency}ms
                  </span>
                )}
              </div>

              <div className="flex flex-col items-end">
                <span className="text-gray-400 text-xs font-semibold">
                  BLACK ({gameState.blackPlayer})
                </span>
                <span
                  className={`text-xl font-bold font-mono mt-0.5 ${gameState.activeColor === "Black" ? "text-blue-400" : "text-white"}`}
                >
                  {formatTime(blackTimeMs)}
                </span>
              </div>
            </div>

            <div className="flex justify-center">
              <div className="grid grid-cols-8 gap-0 border-4 border-gray-950 rounded-lg overflow-hidden shadow-2xl w-full aspect-square max-w-lg">
                {boardGrid.map((square, index) => {
                  const colIdx = index % 8;
                  const rowIdx = Math.floor(index / 8);
                  const isLight = (rowIdx + colIdx) % 2 === 0;

                  const piece = gameState.board[square];
                  const symbol = piece ? pieceSymbols[piece.type] || "?" : "";
                  const isSelected = selectedSquare === square;

                  let squareBg = isLight ? "bg-amber-100" : "bg-amber-800";
                  if (isSelected) {
                    squareBg =
                      "bg-blue-500 ring-4 ring-blue-300 ring-inset";
                  }

                  const pieceColorClass =
                    piece?.color === "White"
                      ? "text-amber-200 drop-shadow-[0_2px_2px_rgba(0,0,0,0.9)]"
                      : "text-gray-950 drop-shadow-[0_1px_1px_rgba(255,255,255,0.4)]";

                  return (
                    <button
                      key={square}
                      onClick={() => handleSquareClick(square)}
                      className={`${squareBg} flex items-center justify-center relative select-none w-full aspect-square transition-all focus:outline-none`}
                    >
                      {symbol && (
                        <span
                          className={`text-4xl sm:text-5xl font-normal leading-none ${pieceColorClass}`}
                        >
                          {symbol}
                        </span>
                      )}

                      {colIdx === 0 && (
                        <span
                          className={`absolute left-0.5 top-0.5 text-[9px] font-bold ${isLight ? "text-amber-800" : "text-amber-200"}`}
                        >
                          {square[1]}
                        </span>
                      )}
                      {rowIdx === 7 && (
                        <span
                          className={`absolute right-0.5 bottom-0.5 text-[9px] font-bold ${isLight ? "text-amber-800" : "text-amber-200"}`}
                        >
                          {square[0]}
                        </span>
                      )}
                    </button>
                  );
                })}
              </div>
            </div>

            <div className="bg-gray-800 p-4 rounded-lg border border-gray-700 flex flex-col sm:flex-row items-center justify-between gap-3 text-sm">
              <div>
                {gameState.isFinished ? (
                  <div className="flex flex-col">
                    <span className="text-amber-400 font-bold text-base">
                      Game Over:{" "}
                      {gameState.winner === "Draw"
                        ? "Draw Match"
                        : `${gameState.winner} Wins!`}
                    </span>
                    <span className="text-gray-400 text-xs mt-0.5">
                      Termination Reason: {gameState.terminationReason}
                    </span>
                  </div>
                ) : (
                  <div className="flex items-center gap-2">
                    <div className="w-2.5 h-2.5 rounded-full bg-blue-500 animate-pulse"></div>
                    <span>
                      Active Turn:{" "}
                      <strong className="text-blue-400 font-bold">
                        {gameState.activeColor}
                      </strong>
                    </span>
                  </div>
                )}
              </div>

              <div className="flex gap-2">
                {!gameState.isFinished && (
                  <button
                    onClick={resign}
                    className="px-4 py-2 bg-rose-600 hover:bg-rose-700 text-white rounded font-medium transition-colors"
                  >
                    Resign Match
                  </button>
                )}
                {gameState.isFinished && (
                  <button
                    onClick={() => {
                      setGameState(null);
                      setRoomId(null);
                      setSelectedSquare(null);
                    }}
                    className="px-4 py-2 bg-gray-700 hover:bg-gray-600 rounded font-medium transition-colors"
                  >
                    Back to Lobby
                  </button>
                )}
              </div>
            </div>
          </div>
        )}
      </div>
    </div>
  );
}
