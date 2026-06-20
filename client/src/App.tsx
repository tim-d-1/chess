import { useState, useEffect } from 'react';
import './App.css';

type PieceType = 'p' | 'r' | 'n' | 'b' | 'q' | 'k';
type PieceColor = 'white' | 'black';

interface ChessPiece {
  type: PieceType;
  color: PieceColor;
}

type BoardState = (ChessPiece | null)[];

const INITIAL_BOARD: BoardState = [
  { type: 'r', color: 'black' }, { type: 'n', color: 'black' }, { type: 'b', color: 'black' }, { type: 'q', color: 'black' },
  { type: 'k', color: 'black' }, { type: 'b', color: 'black' }, { type: 'n', color: 'black' }, { type: 'r', color: 'black' },
  { type: 'p', color: 'black' }, { type: 'p', color: 'black' }, { type: 'p', color: 'black' }, { type: 'p', color: 'black' },
  { type: 'p', color: 'black' }, { type: 'p', color: 'black' }, { type: 'p', color: 'black' }, { type: 'p', color: 'black' },
  null, null, null, null, null, null, null, null,
  null, null, null, null, null, null, null, null,
  null, null, null, null, null, null, null, null,
  null, null, null, null, null, null, null, null,
  { type: 'p', color: 'white' }, { type: 'p', color: 'white' }, { type: 'p', color: 'white' }, { type: 'p', color: 'white' },
  { type: 'p', color: 'white' }, { type: 'p', color: 'white' }, { type: 'p', color: 'white' }, { type: 'p', color: 'white' },
  { type: 'r', color: 'white' }, { type: 'n', color: 'white' }, { type: 'b', color: 'white' }, { type: 'q', color: 'white' },
  { type: 'k', color: 'white' }, { type: 'b', color: 'white' }, { type: 'n', color: 'white' }, { type: 'r', color: 'white' }
];

const PIECE_SYMBOLS: Record<string, string> = {
  wp: '♟', wr: '♜', wn: '♞', wb: '♝', wq: '♛', wk: '♚',
  bp: '♟', br: '♜', bn: '♞', bb: '♝', bq: '♛', bk: '♚'
};

const PIECE_NAMES: Record<PieceType, string> = {
  p: 'Pawn',
  r: 'Rook',
  n: 'Knight',
  b: 'Bishop',
  q: 'Queen',
  k: 'King'
};

interface LobbyChallenge {
  id: number;
  creator: string;
  rating: number;
  timeControl: string;
  type: string;
}

interface ServerStats {
  status: string;
  version: string;
  activePlayers: number;
  activeGames: number;
  lobbyChallenges: LobbyChallenge[];
  serverTime: string;
}

function App() {
  const [board, setBoard] = useState<BoardState>(INITIAL_BOARD);
  const [selectedSquare, setSelectedSquare] = useState<number | null>(null);
  const [turn, setTurn] = useState<PieceColor>('white');
  const [gameLog, setGameLog] = useState<string[]>(['Game started. White\'s turn.']);
  const [apiStatus, setApiStatus] = useState<'online' | 'offline' | 'loading'>('loading');
  const [stats, setStats] = useState<ServerStats | null>(null);
  const [whiteTime, setWhiteTime] = useState<number>(600); // 10 minutes in seconds
  const [blackTime, setBlackTime] = useState<number>(600);
  const [activeTab, setActiveTab] = useState<'play' | 'puzzles' | 'computer' | 'stats'>('play');

  // Fetch API Stats
  const fetchStats = async () => {
    setApiStatus('loading');
    
    const urls: string[] = [];
    
    // 1. Check environment variable (Vite style)
    if (import.meta.env.VITE_API_URL) {
      urls.push(`${import.meta.env.VITE_API_URL}/api/chess/stats`);
    }
    
    // 2. Check if running on Azure container apps, and swap host prefix
    const hostname = window.location.hostname;
    if (hostname.includes('azurecontainerapps.io')) {
      const serverHost = hostname.replace('chess-client', 'chess-api');
      urls.push(`https://${serverHost}/api/chess/stats`);
    }
    
    // 3. Fallbacks for local dev ports
    urls.push('http://localhost:8080/api/chess/stats');
    urls.push('http://localhost:5271/api/chess/stats');
    
    for (const url of urls) {
      try {
        const response = await fetch(url);
        if (response.ok) {
          const data = await response.json();
          setStats(data);
          setApiStatus('online');
          return;
        }
      } catch (e) {
        // Fall back to next URL
      }
    }
    setApiStatus('offline');
  };

  useEffect(() => {
    fetchStats();
  }, []);

  // Timer Effect
  useEffect(() => {
    const timer = setInterval(() => {
      if (turn === 'white') {
        setWhiteTime(t => (t > 0 ? t - 1 : 0));
      } else {
        setBlackTime(t => (t > 0 ? t - 1 : 0));
      }
    }, 1000);
    return () => clearInterval(timer);
  }, [turn]);

  // Convert index to algebraic chess notation (e.g. e4)
  const getAlgebraicNotation = (index: number): string => {
    const file = String.fromCharCode(97 + (index % 8)); // a-h
    const rank = 8 - Math.floor(index / 8); // 1-8
    return `${file}${rank}`;
  };

  // Reset Game
  const resetGame = () => {
    setBoard(INITIAL_BOARD);
    setSelectedSquare(null);
    setTurn('white');
    setWhiteTime(600);
    setBlackTime(600);
    setGameLog(['Game restarted. White\'s turn.']);
  };

  // Handle computer turn (mock opponent)
  const makeComputerMove = (currentBoard: BoardState) => {
    // Find all black pieces
    const blackPieceIndexes: number[] = [];
    currentBoard.forEach((piece, index) => {
      if (piece && piece.color === 'black') {
        blackPieceIndexes.push(index);
      }
    });

    if (blackPieceIndexes.length === 0) return;

    // Pick a random piece and try to move it forward/diagonally or to a random empty square
    setTimeout(() => {
      let moved = false;
      let attempts = 0;

      while (!moved && attempts < 50) {
        attempts++;
        const fromIndex = blackPieceIndexes[Math.floor(Math.random() * blackPieceIndexes.length)];
        const piece = currentBoard[fromIndex];
        if (!piece) continue;

        // Try a few target squares close to the piece
        const targets = [
          fromIndex + 8, // Down 1 row
          fromIndex + 16, // Down 2 rows
          fromIndex + 7, // Diagonal capture
          fromIndex + 9, // Diagonal capture
          fromIndex - 8,
          fromIndex - 1
        ].filter(idx => idx >= 0 && idx < 64 && idx !== fromIndex);

        if (targets.length === 0) continue;
        const toIndex = targets[Math.floor(Math.random() * targets.length)];

        // Move piece
        const nextBoard = [...currentBoard];
        nextBoard[toIndex] = piece;
        nextBoard[fromIndex] = null;

        const pieceName = PIECE_NAMES[piece.type];
        const logMsg = `Black: ${pieceName} ${getAlgebraicNotation(fromIndex)} ➔ ${getAlgebraicNotation(toIndex)}`;
        
        setBoard(nextBoard);
        setGameLog(prev => [...prev, logMsg]);
        setTurn('white');
        moved = true;
      }
    }, 800);
  };

  // Handle Square Click
  const handleSquareClick = (index: number) => {
    const clickedPiece = board[index];

    // If a piece was already selected
    if (selectedSquare !== null) {
      // Don't do anything if clicked the same square
      if (selectedSquare === index) {
        setSelectedSquare(null);
        return;
      }

      const activePiece = board[selectedSquare];
      if (activePiece && activePiece.color === turn) {
        // Capture/Move
        const nextBoard = [...board];
        nextBoard[index] = activePiece;
        nextBoard[selectedSquare] = null;

        const pieceName = PIECE_NAMES[activePiece.type];
        const logMsg = `${activePiece.color === 'white' ? 'White' : 'Black'}: ${pieceName} ${getAlgebraicNotation(selectedSquare)} ➔ ${getAlgebraicNotation(index)}`;

        setBoard(nextBoard);
        setGameLog(prev => [...prev, logMsg]);
        setSelectedSquare(null);

        // Toggle turn
        const nextTurn = turn === 'white' ? 'black' : 'white';
        setTurn(nextTurn);

        // Trigger computer turn if single player mode and it's black's turn
        if (nextTurn === 'black') {
          makeComputerMove(nextBoard);
        }
      } else {
        setSelectedSquare(null);
      }
    } else {
      // Select the piece if it belongs to current player
      if (clickedPiece && clickedPiece.color === turn) {
        setSelectedSquare(index);
      }
    }
  };

  // Format seconds to MM:SS
  const formatTime = (seconds: number): string => {
    const mins = Math.floor(seconds / 60);
    const secs = seconds % 60;
    return `${mins.toString().padStart(2, '0')}:${secs.toString().padStart(2, '0')}`;
  };

  return (
    <div className="app-container">
      {/* SIDEBAR */}
      <aside className="sidebar">
        <div className="logo-container">
          <div className="logo-icon">♞</div>
          <div className="logo-text">chess<span className="logo-span">.net</span></div>
        </div>

        <ul className="nav-links">
          <li className="nav-item">
            <button 
              className={`nav-button ${activeTab === 'play' ? 'active' : ''}`}
              onClick={() => setActiveTab('play')}
            >
              <span className="nav-icon">🎮</span>
              <span>Play Online</span>
            </button>
          </li>
          <li className="nav-item">
            <button 
              className={`nav-button ${activeTab === 'computer' ? 'active' : ''}`}
              onClick={() => setActiveTab('computer')}
            >
              <span className="nav-icon">🤖</span>
              <span>vs Computer</span>
            </button>
          </li>
          <li className="nav-item">
            <button 
              className={`nav-button ${activeTab === 'puzzles' ? 'active' : ''}`}
              onClick={() => setActiveTab('puzzles')}
            >
              <span className="nav-icon">🧩</span>
              <span>Puzzles</span>
            </button>
          </li>
          <li className="nav-item">
            <button 
              className={`nav-button ${activeTab === 'stats' ? 'active' : ''}`}
              onClick={() => setActiveTab('stats')}
            >
              <span className="nav-icon">📊</span>
              <span>Server Stats</span>
            </button>
          </li>
        </ul>
      </aside>

      {/* MAIN CONTENT */}
      <main className="main-content">
        <header className="main-header">
          <div className="header-title-section">
            <h1>Chess Arena</h1>
            <p>A lightweight, high-performance chess environment.</p>
          </div>
          <div className="api-status-badge">
            <span className="stat-label">ASP.NET Server: </span>
            <span className={`status-indicator ${apiStatus}`}></span>
            <span style={{ textTransform: 'capitalize' }}>{apiStatus}</span>
          </div>
        </header>

        <div className="game-grid">
          {/* LEFT: BOARD */}
          <div className="board-container">
            {/* Opponent Info */}
            <div className="player-info-bar">
              <div className="player-profile">
                <span className="player-avatar">🤖</span>
                <span className="player-name">ChessBot (AI)</span>
                <span className="player-rating">1500</span>
              </div>
              <div className="player-timer">{formatTime(blackTime)}</div>
            </div>

            {/* Chessboard Grid */}
            <div className="chessboard">
              {board.map((piece, index) => {
                const row = Math.floor(index / 8);
                const col = index % 8;
                const isLight = (row + col) % 2 === 0;
                const isSelected = selectedSquare === index;
                
                // Show simple dots for basic possible pawn moves
                const isHighlighted = false;

                return (
                  <div
                    key={index}
                    id={`square-${index}`}
                    className={`chess-square ${isLight ? 'light' : 'dark'} ${isSelected ? 'selected' : ''} ${isHighlighted ? 'highlighted' : ''}`}
                    onClick={() => handleSquareClick(index)}
                  >
                    {piece && (
                      <span className={`chess-piece ${piece.color} ${piece.type}`}>
                        {PIECE_SYMBOLS[`${piece.color[0]}${piece.type}`]}
                      </span>
                    )}
                  </div>
                );
              })}
            </div>

            {/* Player Info */}
            <div className="player-info-bar">
              <div className="player-profile">
                <span className="player-avatar">👤</span>
                <span className="player-name">You</span>
                <span className="player-rating">1200</span>
              </div>
              <div className="player-timer">{formatTime(whiteTime)}</div>
            </div>
          </div>

          {/* RIGHT: CONTROL PANEL */}
          <div className="control-panel">
            <div className="control-card">
              <h2>Play Chess</h2>
              <p className="subtitle">Choose a game mode or join a lobby challenge</p>

              <div className="cta-buttons">
                <button className="btn-primary" onClick={resetGame}>
                  <span className="btn-icon-large">⚡</span>
                  New Game (10 min)
                </button>
                <button className="btn-secondary" onClick={fetchStats}>
                  <span className="btn-icon-large">🔄</span>
                  Refresh API Stats
                </button>
              </div>

              <div className="game-log">
                {gameLog.map((log, idx) => (
                  <div key={idx} className="log-entry">
                    <span>{idx + 1}.</span> {log}
                  </div>
                ))}
              </div>

              <div className="game-controls-row">
                <button onClick={resetGame}>Restart</button>
                <button onClick={() => {
                  setTurn(turn === 'white' ? 'black' : 'white');
                  setGameLog(prev => [...prev, `Turn skipped to ${turn === 'white' ? 'Black' : 'White'}`]);
                }}>Flip Turn</button>
              </div>
            </div>

            {/* Live Challenges / Server stats card */}
            <div className="control-card">
              <h2>Live Lobby</h2>
              <p className="subtitle">Fetched from C# ASP.NET Core server</p>

              {apiStatus === 'online' && stats ? (
                <div>
                  <div className="stats-list">
                    <div className="stat-item">
                      <span className="stat-label">Active Players</span>
                      <span className="stat-value">{stats.activePlayers}</span>
                    </div>
                    <div className="stat-item">
                      <span className="stat-label">Active Games</span>
                      <span className="stat-value">{stats.activeGames}</span>
                    </div>
                    <div className="stat-item">
                      <span className="stat-label">Server Version</span>
                      <span className="stat-value">{stats.version}</span>
                    </div>
                  </div>

                  <h3 style={{ fontSize: '14px', marginTop: '16px', marginBottom: '8px', color: 'var(--text-secondary)' }}>
                    Challenges Waiting for Opponents:
                  </h3>
                  
                  <div className="lobby-list">
                    {stats.lobbyChallenges.map((challenge) => (
                      <div 
                        key={challenge.id} 
                        className="lobby-item"
                        onClick={() => {
                          setGameLog(prev => [...prev, `Joined challenge by ${challenge.creator} (${challenge.timeControl})`]);
                          setTurn('white');
                        }}
                      >
                        <span className="lobby-creator">👑 {challenge.creator}</span>
                        <span className="lobby-rating">{challenge.rating}</span>
                        <span className="lobby-details">{challenge.timeControl} {challenge.type}</span>
                      </div>
                    ))}
                  </div>
                </div>
              ) : apiStatus === 'loading' ? (
                <div className="empty-state">Connecting to ASP.NET Core API...</div>
              ) : (
                <div className="empty-state">
                  <p>Could not connect to API server.</p>
                  <p style={{ fontSize: '11px', marginTop: '4px' }}>
                    Make sure backend is running (`dotnet run` on port 5271 or docker-compose up)
                  </p>
                </div>
              )}
            </div>
          </div>
        </div>
      </main>
    </div>
  );
}

export default App;
